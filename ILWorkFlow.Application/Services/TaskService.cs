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

    /// <summary>The caller's tasks, newest first, each with its workflow instance number and dashboard attributes.</summary>
    public async Task<Page<TaskListItem>> ListAsync(ClaimsPrincipal user, TaskListRequest request, CancellationToken ct)
    {
        Paging.Check(request.PageNo, request.PageSize);
        var scope = request.Scope ?? TaskListScope.Pending;
        // TaskListStatus carries Elsa's names (a unit test keeps them in step), so it maps by name.
        UserTaskStatus? status = request.Status is { } asked ? Enum.Parse<UserTaskStatus>(asked.ToString()) : null;
        if (request.CreatedFrom > request.CreatedTo) throw Errors.Validation("created_from must not be after created_to.");
        await new InstanceSearchRequestValidator().ValidateAndThrowAsync(new InstanceSearchRequest(request.Filters), ct);

        var me = Caller.From(user);
        var filter = new TaskFilter(CreatedFrom: request.CreatedFrom, CreatedTo: request.CreatedTo);
        if (!string.IsNullOrWhiteSpace(request.InstanceNumber) || request.Filters is { Count: > 0 })
            filter = filter with
            {
                ElsaInstanceIds = await instances.ElsaInstanceIdsAsync(me.Tenant, request.WorkflowDefinitionId, request.InstanceNumber, request.Filters, ct)
            };
        var monitored = scope == TaskListScope.All ? await instances.MonitoredDefinitionsAsync(me, ct) : [];
        var query = new UserTaskQuery
        {
            Statuses = status is { } s ? [s] : [],
            Sort = (request.SortBy ?? TaskSortBy.Created).ToString().ToLowerInvariant(), // Elsa's sort keys: created, updated, due, priority, title
            Descending = (request.SortOrder ?? SortOrder.Desc) == SortOrder.Desc,
            WorkflowDefinitionId = request.WorkflowDefinitionId,
        };
        var reorder = request.SortAttributeKey is { Length: > 0 } key
            ? (keys, token) => ByAttributeAsync(me, keys, key, request.SortOrder != SortOrder.Asc, token)
            : (Func<IReadOnlyList<(string Id, string? InstanceId)>, CancellationToken, Task<IReadOnlyList<string>>>?)null;
        var (items, total) = await tasks.ListAsync(user, query, scope, filter, monitored, request.PageNo, request.PageSize, reorder, ct);
        return new(await WithInstanceDataAsync(me, items, ct), request.PageNo, request.PageSize, total);
    }

    /// <summary>The task ids ordered by one searchable attribute's value (its typed column: number, then moment, then text). Tasks
    /// whose instance has no value come last; the order is stable, so ties keep Elsa's order (newest first).</summary>
    private async Task<IReadOnlyList<string>> ByAttributeAsync(Caller me, IReadOnlyList<(string Id, string? InstanceId)> keys, string attributeKey,
        bool descending, CancellationToken ct)
    {
        var values = await instances.SortValuesAsync(me.Tenant, keys.Select(k => k.InstanceId).OfType<string>().Distinct().ToList(), attributeKey, ct);
        InstanceSearchRow? Value((string Id, string? InstanceId) key) => key.InstanceId is { } id ? values.GetValueOrDefault(id) : null;
        var ordered = keys.OrderBy(key => Value(key) is null);
        ordered = descending
            ? ordered.ThenByDescending(k => Value(k)?.ValNum).ThenByDescending(k => Value(k)?.ValDate).ThenByDescending(k => Value(k)?.ValDateTime)
                .ThenByDescending(k => Value(k)?.ValTime).ThenByDescending(k => Value(k)?.ValText, StringComparer.OrdinalIgnoreCase)
            : ordered.ThenBy(k => Value(k)?.ValNum).ThenBy(k => Value(k)?.ValDate).ThenBy(k => Value(k)?.ValDateTime)
                .ThenBy(k => Value(k)?.ValTime).ThenBy(k => Value(k)?.ValText, StringComparer.OrdinalIgnoreCase);
        return ordered.Select(key => key.Id).ToList();
    }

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
                .Select(a => new TaskFilterAttribute(a.AttributeKey!, a.DisplayName, a.DataType)).ToList()
            : [];
        return new(Enum.GetValues<TaskListScope>(), Enum.GetValues<TaskListStatus>(), Enum.GetValues<TaskSortBy>(), attributes);
    }

    /// <summary>One row per workflow with my numbers and, for a configurator or supervisor, everyone's (decided from the
    /// token). See <see cref="WorkflowTaskCount"/> for what each number counts.</summary>
    public async Task<DashboardCount> CountAsync(ClaimsPrincipal user, string? workflowDefinitionId, CancellationToken ct)
    {
        var me = Caller.From(user);
        var myTasks = (await tasks.CountMineAsync(user, workflowDefinitionId, ct)).ToDictionary(c => c.Definition);
        var (workedOn, holding) = await tasks.MyInstancesAsync(user, ct);
        var myInstances = (await instances.MyInstanceCountsAsync(me, workflowDefinitionId, workedOn, holding, ct)).ToDictionary(c => c.Definition);
        var raisable = (await instances.RaisableDefinitionsAsync(me, ct)).Where(d => string.IsNullOrWhiteSpace(workflowDefinitionId) || d == workflowDefinitionId);

        // Monitored workflows only widen the view of a supervisor (a role that may assign); skip the lookup for anyone else.
        var monitored = me.Can("user-tasks", "assign") ? await instances.MonitoredDefinitionsAsync(me, ct) : [];
        var all = await tasks.CountAllAsync(user, workflowDefinitionId, monitored, ct);
        var allTasks = all?.Counts.ToDictionary(c => c.Definition) ?? [];
        var allInstances = all is null ? []
            : (await instances.AllInstanceCountsAsync(me.Tenant, workflowDefinitionId, all.Value.Definitions, ct)).ToDictionary(c => c.Definition);
        bool InAll(string definition) => all is { } view && (view.Definitions is null || view.Definitions.Contains(definition));

        var canClaim = me.Can("user-tasks", "claim");
        return new(raisable.Union(myTasks.Keys).Union(myInstances.Keys).Union(allTasks.Keys).Union(allInstances.Keys)
            .Order(StringComparer.Ordinal).Select(d =>
            {
                myTasks.TryGetValue(d, out var task);
                myInstances.TryGetValue(d, out var instance);
                allTasks.TryGetValue(d, out var allTask);
                allInstances.TryGetValue(d, out var allInstance);
                var inAll = InAll(d);
                return new WorkflowTaskCount(d, d, canClaim ? task.Available : null, task.Pending, instance.Running, instance.Completed,
                    inAll ? allTask.Available : null, inAll ? allTask.Pending : null, inAll ? allInstance.Running : null, inAll ? allInstance.Completed : null);
            }).ToList());
    }

    /// <summary>Adds each task's instance number and dashboard attributes (submitted values, layout order).</summary>
    private async Task<IReadOnlyList<TaskListItem>> WithInstanceDataAsync(Caller me, IReadOnlyList<UserTaskSummary> items, CancellationToken ct)
    {
        var elsaIds = items.Select(t => t.WorkflowInstanceId).OfType<string>().Distinct().ToList();
        var rows = (await instances.ByElsaInstanceIdsAsync(me.Tenant, elsaIds, ct)).ToDictionary(r => r.ElsaInstanceId!);
        var columns = new Dictionary<(string, int), IReadOnlyList<DashboardColumn>>();
        var result = new List<TaskListItem>();
        foreach (var task in items)
        {
            if (task.WorkflowInstanceId is null || !rows.TryGetValue(task.WorkflowInstanceId, out var row))
            {
                result.Add(new TaskListItem(task));
                continue;
            }
            var key = (row.WorkflowDefinitionId, row.AttributeConfigVersion);
            if (!columns.TryGetValue(key, out var layout))
                columns[key] = layout = await attributeConfigurations.FindPayloadAsync(key.Item1, key.Item2, ct) is { } payload
                    ? DashboardLayout.Columns(payload, await layouts.FindKeysAsync(key.Item1, key.Item2, ct))
                    : [];
            var values = InstanceData.Values(JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(row.CurrentData, AttributeConfigurationLookup.Json));
            result.Add(new TaskListItem(task)
            {
                InstanceNumber = row.InstanceNumber,
                Attributes = layout.Select(c => new TaskAttribute(c.Sequence, c.AttributeKey, c.DisplayName,
                    values.TryGetValue(c.AttributeKey!, out var value) ? Text(value) : null)).ToList(),
            });
        }
        return result;
    }

    /// <summary>The value as stored: a string bare, a number or boolean as written, null when empty.</summary>
    private static string? Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText(),
    };

    public async Task<UserTaskDetail> GetAsync(ClaimsPrincipal user, string? taskId, CancellationToken ct) =>
        await tasks.GetAsync(user, Required(taskId), ct) ?? throw new DomainException(ErrorCode.NotFound, "Task not found.");

    public async Task<Page<UserTaskEventSummary>> GetEventsAsync(ClaimsPrincipal user, string? taskId, int pageNo, int pageSize, CancellationToken ct)
    {
        Paging.Check(pageNo, pageSize);
        var events = await tasks.GetEventsAsync(user, Required(taskId), ct) ?? throw new DomainException(ErrorCode.NotFound, "Task not found.");
        return Paging.Of(events, pageNo, pageSize);
    }

    private static string Required(string? taskId) => string.IsNullOrWhiteSpace(taskId) ? throw Errors.Validation("task_id is required.") : taskId;

    public Task<UserTaskOperationResult> ClaimAsync(ClaimsPrincipal user, TaskCommandRequest request, CancellationToken ct) =>
        tasks.ClaimAsync(user, request.TaskId, request.ExpectedRevision!.Value, request.OperationId, ct);

    public Task<UserTaskOperationResult> ReleaseAsync(ClaimsPrincipal user, TaskCommandRequest request, CancellationToken ct) =>
        tasks.ReleaseAsync(user, request.TaskId, request.ExpectedRevision!.Value, request.OperationId, ct);

    public Task<UserTaskOperationResult> AssignAsync(ClaimsPrincipal user, AssignTaskRequest request, CancellationToken ct) =>
        tasks.AssignAsync(user, request.TaskId, request.ExpectedRevision!.Value, request.UserId!, request.Reason!, request.OperationId, ct);
}
