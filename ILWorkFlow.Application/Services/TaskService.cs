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

    /// <summary>The tasks of a scope (the caller's own, or everyone's as their dashboard count), newest first, each with its workflow instance number and dashboard attributes.</summary>
    public async Task<Page<TaskListItem>> ListAsync(ClaimsPrincipal user, TaskListRequest request, CancellationToken ct)
    {
        Paging.Check(request.PageNo, request.PageSize);
        var scope = request.Scope ?? TaskListScope.Pending;
        // TaskListStatus carries Elsa's names (a unit test keeps them in step), so it maps by name.
        UserTaskStatus? status = request.Status is { } asked ? Enum.Parse<UserTaskStatus>(asked.ToString()) : null;
        if (request.CreatedFrom > request.CreatedTo) throw Errors.Validation("created_from must not be after created_to.");
        await new InstanceSearchRequestValidator().ValidateAndThrowAsync(new InstanceSearchRequest(request.Filters), ct);

        var me = Caller.From(user);
        var filter = new TaskFilter();
        // The dashboard count's rule: whose work is shown depends on the caller, unless they ask for mine. A monitor also keeps
        // their own work in the workflows they do not monitor, so no task of theirs is hidden.
        var everyones = request.Mine && scope != TaskListScope.All ? []
            : await tasks.EveryonesDefinitionsAsync(user, await instances.MonitoredDefinitionsAsync(me, ct), ct);
        // Running and Completed are about instances: ours says which, one task of each is listed.
        var instanceStatus = scope switch { TaskListScope.Running => InstanceStatus.Open, TaskListScope.Completed => InstanceStatus.Completed, _ => null };
        (Caller, IReadOnlyCollection<string>, IReadOnlyCollection<string>, IReadOnlyCollection<string>)? involving = null;
        if (instanceStatus is not null && everyones is not null)
        {
            var (workedOn, holding) = await tasks.MyInstancesAsync(user, ct);
            involving = (me, workedOn, holding, everyones);
        }
        // Conditions on the instance (its number, attributes, the day it was raised) are answered by our table.
        if (!string.IsNullOrWhiteSpace(request.InstanceNumber) || request.Filters is { Count: > 0 } || request.CreatedFrom is not null || request.CreatedTo is not null
            || instanceStatus is not null)
            filter = filter with
            {
                ElsaInstanceIds = await instances.ElsaInstanceIdsAsync(me.Tenant, request.WorkflowDefinitionId, request.InstanceNumber, request.Filters,
                    request.CreatedFrom, request.CreatedTo, instanceStatus, involving, ct)
            };
        var query = new UserTaskQuery
        {
            Statuses = status is { } s ? [s] : [],
            Sort = "created", Descending = true, // newest task first: the default order, and the last tie-breaker of a sort list
            WorkflowDefinitionId = request.WorkflowDefinitionId,
        };
        var reorder = request.SortBy?.Trim() is { Length: > 0 } sortBy
            ? (keys, token) => SortAsync(me, keys, sortBy, request.SortOrder == SortOrder.Desc, token)
            : (Func<IReadOnlyList<(string Id, string? InstanceId)>, CancellationToken, Task<IReadOnlyList<string>>>?)null;
        var (items, total) = await tasks.ListAsync(user, query, scope, filter, everyones, request.PageNo, request.PageSize, reorder, ct);
        return new(await WithInstanceDataAsync(me, items, ct), request.PageNo, request.PageSize, total);
    }

    /// <summary>The instance dates sort_by can name; any other key is a searchable attribute.</summary>
    public static readonly string[] SortDates = ["created_at", "updated_at"];

    /// <summary>The task ids ordered by <paramref name="sortBy"/>: an instance date, or a searchable attribute's typed value (number,
    /// then moment, then text). Tasks without a value come last; the order is stable, so ties keep Elsa's order (newest first).</summary>
    private async Task<IReadOnlyList<string>> SortAsync(Caller me, IReadOnlyList<(string Id, string? InstanceId)> keys, string sortBy, bool descending,
        CancellationToken ct)
    {
        var instanceIds = keys.Select(k => k.InstanceId).OfType<string>().Distinct().ToList();
        if (SortDates.Contains(sortBy, StringComparer.OrdinalIgnoreCase))
        {
            var rows = (await instances.ByElsaInstanceIdsAsync(me.Tenant, instanceIds, ct)).ToDictionary(r => r.ElsaInstanceId!);
            var created = string.Equals(sortBy, "created_at", StringComparison.OrdinalIgnoreCase);
            DateTimeOffset? Date((string Id, string? InstanceId) key) =>
                key.InstanceId is { } id && rows.TryGetValue(id, out var row) ? created ? row.CreatedAt : row.UpdatedAt : null;
            return Then(keys.OrderBy(k => Date(k) is null), Date, descending).Select(key => key.Id).ToList();
        }
        var values = await instances.SortValuesAsync(me.Tenant, instanceIds, sortBy, ct);
        InstanceSearchRow? Value((string Id, string? InstanceId) key) => key.InstanceId is { } id ? values.GetValueOrDefault(id) : null;
        return Then(Then(Then(Then(Then(keys.OrderBy(k => Value(k) is null),
                k => Value(k)?.ValNum, descending), k => Value(k)?.ValDate, descending), k => Value(k)?.ValDateTime, descending),
                k => Value(k)?.ValTime, descending), k => Value(k)?.ValText, descending, StringComparer.OrdinalIgnoreCase)
            .Select(key => key.Id).ToList();
    }

    private static IOrderedEnumerable<T> Then<T, TKey>(IOrderedEnumerable<T> ordered, Func<T, TKey> key, bool descending, IComparer<TKey>? comparer = null) =>
        descending ? ordered.ThenByDescending(key, comparer) : ordered.ThenBy(key, comparer);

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

    /// <summary>One row per workflow; the token picks everyone's numbers (configurator, monitor) or the caller's own. See
    /// <see cref="WorkflowTaskCount"/> for what each number counts.</summary>
    public async Task<DashboardCount> CountAsync(ClaimsPrincipal user, string? workflowDefinitionId, CancellationToken ct)
    {
        var me = Caller.From(user);
        // Monitored workflows only widen the view of a role that may view tasks; skip the lookup for anyone else.
        var monitored = me.Can("user-tasks", "view") ? await instances.MonitoredDefinitionsAsync(me, ct) : [];
        if (await tasks.CountAllAsync(user, workflowDefinitionId, monitored, ct) is { } all)
        {
            var allTasks = all.Counts.ToDictionary(c => c.Definition);
            var allInstances = (await instances.AllInstanceCountsAsync(me.Tenant, workflowDefinitionId, all.Definitions, ct)).ToDictionary(c => c.Definition);
            // A monitor sees each monitored workflow (zeros included); a configurator every workflow with numbers or that they can raise.
            var rows = all.Definitions?.Where(d => string.IsNullOrWhiteSpace(workflowDefinitionId) || d == workflowDefinitionId)
                ?? (await RaisableAsync(me, workflowDefinitionId, ct)).Union(allTasks.Keys).Union(allInstances.Keys);
            return new(rows.Distinct().Order(StringComparer.Ordinal).Select(d =>
            {
                allTasks.TryGetValue(d, out var task);
                allInstances.TryGetValue(d, out var instance);
                return new WorkflowTaskCount(d, d, task.Available, task.Pending, instance.Running, instance.Completed);
            }).ToList());
        }

        var myTasks = (await tasks.CountMineAsync(user, workflowDefinitionId, ct)).ToDictionary(c => c.Definition);
        var (workedOn, holding) = await tasks.MyInstancesAsync(user, ct);
        var myInstances = (await instances.MyInstanceCountsAsync(me, workflowDefinitionId, workedOn, holding, ct)).ToDictionary(c => c.Definition);
        var canClaim = me.Can("user-tasks", "claim");
        return new((await RaisableAsync(me, workflowDefinitionId, ct)).Union(myTasks.Keys).Union(myInstances.Keys).Order(StringComparer.Ordinal).Select(d =>
        {
            myTasks.TryGetValue(d, out var task);
            myInstances.TryGetValue(d, out var instance);
            return new WorkflowTaskCount(d, d, canClaim ? task.Available : null, task.Pending, instance.Running, instance.Completed);
        }).ToList());
    }

    private async Task<IEnumerable<string>> RaisableAsync(Caller me, string? workflowDefinitionId, CancellationToken ct) =>
        (await instances.RaisableDefinitionsAsync(me, ct)).Where(d => string.IsNullOrWhiteSpace(workflowDefinitionId) || d == workflowDefinitionId);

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

    private static string Required(string? taskId) => string.IsNullOrWhiteSpace(taskId) ? throw Errors.Validation("task_id is required.") : taskId;

    public Task<UserTaskOperationResult> ClaimAsync(ClaimsPrincipal user, TaskCommandRequest request, CancellationToken ct) =>
        tasks.ClaimAsync(user, request.TaskId, request.ExpectedRevision!.Value, request.OperationId, ct);

    public Task<UserTaskOperationResult> ReleaseAsync(ClaimsPrincipal user, TaskCommandRequest request, CancellationToken ct) =>
        tasks.ReleaseAsync(user, request.TaskId, request.ExpectedRevision!.Value, request.OperationId, ct);

    public Task<UserTaskOperationResult> AssignAsync(ClaimsPrincipal user, AssignTaskRequest request, CancellationToken ct) =>
        tasks.AssignAsync(user, request.TaskId, request.ExpectedRevision!.Value, request.UserId!, request.Reason!, request.OperationId, ct);
}
