using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;
using FluentValidation;
using ILWorkFlow.Application.Validator.WorkflowInstances;
using ILWorkFlow.Contracts.DashboardLayouts;
using ILWorkFlow.Contracts.WorkflowInstances;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;
using ILWorkFlow.Infrastructure.Services;
using ILWorkFlow.Infrastructure.Workflows;

namespace ILWorkFlow.Application.Services;

/// <summary>Task commands and reads for the caller. Elsa applies its own access rules through <see cref="ITaskInfra"/>;
/// this adds ours: review attributes only travel through the workflow-instances API, so every change leaves an audit row.</summary>
public sealed class TaskService(ITaskInfra tasks, IWorkflowInstanceInfra instances, IDashboardLayoutInfra layouts, IAttributeConfigurationLookup attributeConfigurations,
    IWorkflowConfigurationVersionInfra configurations)
{

    /// <summary>The instances of a scope (the caller's own, or everyone's as their dashboard count) from our table, one row each, newest
    /// first, with its dashboard attributes and the task that matters now (<see cref="Infrastructure.Workflows.Rules.CurrentTask"/>).</summary>
    public async Task<Page<TaskListItem>> ListAsync(ClaimsPrincipal user, TaskListRequest request, CancellationToken ct)
    {
        Paging.Check(request.PageNo, request.PageSize);
        var scope = request.Scope ?? TaskListScope.Pending;
        // TaskListStatus carries Elsa's names (a unit test keeps them in step), so it maps by name.
        UserTaskStatus? status = request.Status is { } asked ? Enum.Parse<UserTaskStatus>(asked.ToString()) : null;
        if (request.CreatedFrom > request.CreatedTo) throw Errors.Validation("created_from must not be after created_to.");
        await new InstanceSearchRequestValidator().ValidateAndThrowAsync(new InstanceSearchRequest(request.Filters), ct);

        var me = Caller.From(user);
        // The dashboard count's rule: whose work is shown depends on the caller, unless they ask for mine. A monitor also keeps
        // their own work in the workflows they do not monitor, so nothing of theirs is hidden.
        var everyones = request.Mine && scope != TaskListScope.All ? []
            : await tasks.EveryonesDefinitionsAsync(user, await instances.MonitoredDefinitionsAsync(me, ct), ct);
        if (scope == TaskListScope.All && everyones is { Count: 0 })
            throw new DomainException(ErrorCode.Forbidden, "scope All needs a configurator, or a monitor (with user-tasks:view) of at least one workflow.");

        var instanceStatuses = new List<string>();
        if (scope == TaskListScope.Running) instanceStatuses.Add(InstanceStatus.Open);
        if (scope == TaskListScope.Completed) instanceStatuses.Add(InstanceStatus.Completed);
        // Completed and Cancelled mean the whole instance: an open one also has completed tasks, of its earlier stages.
        if (status == UserTaskStatus.Completed) instanceStatuses.Add(InstanceStatus.Completed);
        if (status == UserTaskStatus.Cancelled) instanceStatuses.Add(InstanceStatus.Cancelled);

        // Who holds or may claim a task only Elsa knows, so those instances come from it; everything else our table answers.
        var aboutTasks = scope is TaskListScope.Available or TaskListScope.Pending;
        if (!aboutTasks && status is (UserTaskStatus.Completed or UserTaskStatus.Cancelled)) status = null;
        var withTask = aboutTasks || status is not null
            ? await tasks.InstanceIdsAsync(user, scope, everyones, status, request.WorkflowDefinitionId, ct) : null;
        (Caller, IReadOnlyCollection<string>, IReadOnlyCollection<string>, IReadOnlyCollection<string>)? involving = null;
        if (scope is TaskListScope.Running or TaskListScope.Completed && everyones is not null)
        {
            var (workedOn, holding) = await tasks.MyInstancesAsync(user, ct);
            involving = (me, workedOn, holding, everyones);
        }
        var (rows, total) = await instances.ListAsync(me.Tenant, new InstanceListFilter(request.WorkflowDefinitionId, request.InstanceNumber, request.Filters,
            request.CreatedFrom, request.CreatedTo, instanceStatuses, scope == TaskListScope.All ? everyones : null, withTask, involving,
            request.SortBy?.Trim() is { Length: > 0 } sortBy ? sortBy : null, request.SortOrder == SortOrder.Desc), request.PageNo, request.PageSize, ct);
        var current = await tasks.CurrentTasksAsync(user, scope, everyones, status, rows.ToDictionary(r => r.ElsaInstanceId!, r => r.Status), ct);
        return new(await ItemsAsync(rows, current, ct), request.PageNo, request.PageSize, total);
    }

    /// <summary>The instance dates sort_by can name; any other key is a searchable attribute.</summary>
    public static readonly string[] SortDates = ["created_at", "updated_at"];

    /// <summary>What the task list can filter on for one workflow: from its newest published version (the searchable
    /// attributes of the attribute configuration it is paired with). 404 when nothing is published.</summary>
    public async Task<TaskFilterOptions> FiltersAsync(string? workflowDefinitionId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(workflowDefinitionId)) throw Errors.Validation("workflow_definition_id is required.");
        var published = (await configurations.ListAsync(workflowDefinitionId, ct)).LastOrDefault(x => x.Ready && x.Frozen)
            ?? throw new DomainException(ErrorCode.NotFound, "This workflow has no published version.");
        var attributes = published.AttrConfigVersionId is { } version
            && await attributeConfigurations.FindPayloadAsync(workflowDefinitionId, version, ct) is { } payload
            ? InstanceData.Attributes(payload).Where(a => a.IsSearchable == true)
                .Select(a => new TaskFilterAttribute(a.AttributeKey!, a.DisplayName, a.DataType,
                    // Domain values come from the office's masters (by a.MasterCode); this API only carries the shape.
                    string.Equals(a.DataType, "Dropdown", StringComparison.OrdinalIgnoreCase) ? [] : null)).ToList()
            : [];
        return new(Enum.GetValues<TaskListScope>(), Enum.GetValues<TaskListStatus>(), [.. SortDates, .. attributes.Select(a => a.AttributeKey)],
            Enum.GetValues<SortOrder>(), attributes);
    }

    /// <summary>One row per workflow; the token picks everyone's numbers (configurator: every workflow; monitor: those they monitor) or the
    /// caller's own (anyone, and a monitor in the workflows they do not monitor). See <see cref="WorkflowTaskCount"/> for what each number counts.</summary>
    public async Task<DashboardCount> CountAsync(ClaimsPrincipal user, string? workflowDefinitionId, CancellationToken ct)
    {
        var me = Caller.From(user);
        // Monitored workflows only widen the view of a role that may view tasks; skip the lookup for anyone else.
        var monitored = me.Can("user-tasks", "view") ? await instances.MonitoredDefinitionsAsync(me, ct) : [];
        if (await tasks.CountAllAsync(user, workflowDefinitionId, monitored, ct) is not { } all)
            return new((await MyCountsAsync(user, me, workflowDefinitionId, ct)).OrderBy(w => w.WorkflowDefinitionId, StringComparer.Ordinal).ToList());

        var allTasks = all.Counts.ToDictionary(c => c.Definition);
        var allInstances = (await instances.AllInstanceCountsAsync(me.Tenant, workflowDefinitionId, all.Definitions, ct)).ToDictionary(c => c.Definition);
        // A monitor sees each monitored workflow (zeros included); a configurator every workflow with numbers or that they can raise.
        var everyones = (all.Definitions?.Where(d => string.IsNullOrWhiteSpace(workflowDefinitionId) || d == workflowDefinitionId)
            ?? (await RaisableAsync(me, workflowDefinitionId, ct)).Union(allTasks.Keys).Union(allInstances.Keys)).Distinct().Select(d =>
        {
            allTasks.TryGetValue(d, out var task);
            allInstances.TryGetValue(d, out var instance);
            return new WorkflowTaskCount(d, d, task.Available, task.Pending, instance.Running, instance.Completed);
        });
        // Monitoring one workflow must not hide the others a monitor raises or works in: those show their own numbers, as the list does.
        var own = all.Definitions is null ? [] : (await MyCountsAsync(user, me, workflowDefinitionId, ct)).Where(w => !all.Definitions.Contains(w.WorkflowDefinitionId));
        return new(everyones.Concat(own).OrderBy(w => w.WorkflowDefinitionId, StringComparer.Ordinal).ToList());
    }

    /// <summary>The caller's own numbers, for every workflow they can raise or take part in.</summary>
    private async Task<IEnumerable<WorkflowTaskCount>> MyCountsAsync(ClaimsPrincipal user, Caller me, string? workflowDefinitionId, CancellationToken ct)
    {
        var myTasks = (await tasks.CountMineAsync(user, workflowDefinitionId, ct)).ToDictionary(c => c.Definition);
        var (workedOn, holding) = await tasks.MyInstancesAsync(user, ct);
        var myInstances = (await instances.MyInstanceCountsAsync(me, workflowDefinitionId, workedOn, holding, ct)).ToDictionary(c => c.Definition);
        var canClaim = me.Can("user-tasks", "claim");
        return (await RaisableAsync(me, workflowDefinitionId, ct)).Union(myTasks.Keys).Union(myInstances.Keys).Select(d =>
        {
            myTasks.TryGetValue(d, out var task);
            myInstances.TryGetValue(d, out var instance);
            return new WorkflowTaskCount(d, d, canClaim ? task.Available : null, task.Pending, instance.Running, instance.Completed);
        });
    }

    private async Task<IEnumerable<string>> RaisableAsync(Caller me, string? workflowDefinitionId, CancellationToken ct) =>
        (await instances.RaisableDefinitionsAsync(me, ct)).Where(d => string.IsNullOrWhiteSpace(workflowDefinitionId) || d == workflowDefinitionId);

    /// <summary>One item per instance: its current task, number and dashboard attributes (submitted values, layout order).</summary>
    private async Task<IReadOnlyList<TaskListItem>> ItemsAsync(IReadOnlyList<WorkflowInstanceRecord> rows, IReadOnlyDictionary<string, UserTaskSummary> current,
        CancellationToken ct)
    {
        var columns = new Dictionary<(string, int), IReadOnlyList<DashboardColumn>>();
        var result = new List<TaskListItem>();
        foreach (var row in rows)
        {
            var key = (row.WorkflowDefinitionId, row.AttributeConfigVersion);
            if (!columns.TryGetValue(key, out var layout))
                columns[key] = layout = await attributeConfigurations.FindPayloadAsync(key.Item1, key.Item2, ct) is { } payload
                    ? DashboardLayout.Columns(payload, await layouts.FindKeysAsync(key.Item1, key.Item2, ct))
                    : [];
            var values = InstanceData.Values(JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(row.CurrentData, AttributeConfigurationLookup.Json));
            result.Add(new TaskListItem(current.GetValueOrDefault(row.ElsaInstanceId!) ?? WithoutTask(row))
            {
                InstanceNumber = row.InstanceNumber,
                Attributes = layout.Select(c => new TaskAttribute(c.Sequence, c.AttributeKey, c.DisplayName,
                    values.TryGetValue(c.AttributeKey!, out var value) ? Text(value) : null)).ToList(),
            });
        }
        return result;
    }

    /// <summary>An instance Elsa has no task for (just submitted, or no stage needed anyone): the row stays, with an empty task id.</summary>
    private static UserTaskSummary WithoutTask(WorkflowInstanceRecord row) => new()
    {
        Id = "", Title = "", AllowedActions = [], WorkflowInstanceId = row.ElsaInstanceId, WorkflowDefinitionId = row.WorkflowDefinitionId,
        WorkflowDefinitionVersion = row.WorkflowVersion, CreatedAt = row.CreatedAt, UpdatedAt = row.UpdatedAt,
        Status = row.Status switch { InstanceStatus.Completed => nameof(UserTaskStatus.Completed), InstanceStatus.Cancelled => nameof(UserTaskStatus.Cancelled), _ => "" },
    };

    /// <summary>The value as stored: a string bare, a number or boolean as written, null when empty.</summary>
    private static string? Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText(),
    };

    public async Task<UserTaskDetail> GetAsync(ClaimsPrincipal user, string? taskId, CancellationToken ct) =>
        await tasks.GetAsync(user, Required(taskId), ct) ?? throw new DomainException(ErrorCode.NotFound, "Task not found.");

    private static string Required(string? taskId) => string.IsNullOrWhiteSpace(taskId) ? throw Errors.Validation("task_id is required.") : taskId;

    public Task<UserTaskOperationResult> ClaimAsync(ClaimsPrincipal user, TaskCommandRequest request, CancellationToken ct) =>
        tasks.ClaimAsync(user, request.TaskId, request.ExpectedRevision!.Value, request.OperationId, ct);

    public Task<UserTaskOperationResult> ReleaseAsync(ClaimsPrincipal user, TaskCommandRequest request, CancellationToken ct) =>
        tasks.ReleaseAsync(user, request.TaskId, request.ExpectedRevision!.Value, request.OperationId, ct);

    public Task<UserTaskOperationResult> AssignAsync(ClaimsPrincipal user, AssignTaskRequest request, CancellationToken ct) =>
        tasks.AssignAsync(user, request.TaskId, request.ExpectedRevision!.Value, request.UserId!, request.Reason!, request.OperationId, ct);
}
