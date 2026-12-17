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
        foreach (var (entry, i) in (request.Sort ?? []).Select((entry, i) => (entry, i)))
            if (string.IsNullOrWhiteSpace(entry?.Key)) throw Errors.Validation("Every sort entry needs a key.", $"sort[{i}].key");

        var me = Caller.From(user);
        var filter = new TaskFilter();
        // Conditions on the instance (its number, attributes, the day it was raised) are answered by our table.
        if (!string.IsNullOrWhiteSpace(request.InstanceNumber) || request.Filters is { Count: > 0 } || request.CreatedFrom is not null || request.CreatedTo is not null)
            filter = filter with
            {
                ElsaInstanceIds = await instances.ElsaInstanceIdsAsync(me.Tenant, request.WorkflowDefinitionId, request.InstanceNumber, request.Filters,
                    request.CreatedFrom, request.CreatedTo, ct)
            };
        var monitored = scope == TaskListScope.All ? await instances.MonitoredDefinitionsAsync(me, ct) : [];
        var query = new UserTaskQuery
        {
            Statuses = status is { } s ? [s] : [],
            Sort = "created", Descending = true, // newest task first: the default order, and the last tie-breaker of a sort list
            WorkflowDefinitionId = request.WorkflowDefinitionId,
        };
        var reorder = request.Sort is { Count: > 0 } sort
            ? (keys, token) => SortAsync(me, keys, sort, token)
            : (Func<IReadOnlyList<(string Id, string? InstanceId)>, CancellationToken, Task<IReadOnlyList<string>>>?)null;
        var (items, total) = await tasks.ListAsync(user, query, scope, filter, monitored, request.PageNo, request.PageSize, reorder, ct);
        return new(await WithInstanceDataAsync(me, items, ct), request.PageNo, request.PageSize, total);
    }

    /// <summary>The instance dates a sort entry can name; any other key is a searchable attribute.</summary>
    public static readonly string[] SortDates = ["created_at", "updated_at"];

    /// <summary>The task ids in the order of <paramref name="sort"/>: each entry orders the ties of the one before, tasks without a
    /// value last. The order is stable, so the remaining ties keep Elsa's order (newest first).</summary>
    private async Task<IReadOnlyList<string>> SortAsync(Caller me, IReadOnlyList<(string Id, string? InstanceId)> keys, IReadOnlyList<TaskSort> sort,
        CancellationToken ct)
    {
        var instanceIds = keys.Select(k => k.InstanceId).OfType<string>().Distinct().ToList();
        Dictionary<string, WorkflowInstanceRecord>? rows = null;
        var ordered = keys.OrderBy(_ => 0);
        foreach (var entry in sort)
        {
            var descending = entry.SortOrder == SortOrder.Desc;
            var sortKey = entry.Key!.Trim();
            if (SortDates.Contains(sortKey, StringComparer.OrdinalIgnoreCase))
            {
                rows ??= (await instances.ByElsaInstanceIdsAsync(me.Tenant, instanceIds, ct)).ToDictionary(r => r.ElsaInstanceId!);
                var created = string.Equals(sortKey, "created_at", StringComparison.OrdinalIgnoreCase);
                DateTimeOffset? Date((string Id, string? InstanceId) key) =>
                    key.InstanceId is { } id && rows.TryGetValue(id, out var row) ? created ? row.CreatedAt : row.UpdatedAt : null;
                ordered = Then(ordered.ThenBy(k => Date(k) is null), Date, descending);
            }
            else
            {
                var values = await instances.SortValuesAsync(me.Tenant, instanceIds, sortKey, ct);
                InstanceSearchRow? Value((string Id, string? InstanceId) key) => key.InstanceId is { } id ? values.GetValueOrDefault(id) : null;
                // The value's typed column: number, then moment, then text.
                ordered = Then(Then(Then(Then(Then(ordered.ThenBy(k => Value(k) is null),
                    k => Value(k)?.ValNum, descending), k => Value(k)?.ValDate, descending), k => Value(k)?.ValDateTime, descending),
                    k => Value(k)?.ValTime, descending), k => Value(k)?.ValText, descending, StringComparer.OrdinalIgnoreCase);
            }
        }
        return ordered.Select(key => key.Id).ToList();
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
        return new(Enum.GetValues<TaskListScope>(), Enum.GetValues<TaskListStatus>(), SortDates, attributes);
    }

    /// <summary>One row per workflow; the token picks everyone's numbers (configurator, supervisor) or the caller's own. See
    /// <see cref="WorkflowTaskCount"/> for what each number counts.</summary>
    public async Task<DashboardCount> CountAsync(ClaimsPrincipal user, string? workflowDefinitionId, CancellationToken ct)
    {
        var me = Caller.From(user);
        // Monitored workflows only widen the view of a supervisor (a role that may assign); skip the lookup for anyone else.
        var monitored = me.Can("user-tasks", "assign") ? await instances.MonitoredDefinitionsAsync(me, ct) : [];
        if (await tasks.CountAllAsync(user, workflowDefinitionId, monitored, ct) is { } all)
        {
            var allTasks = all.Counts.ToDictionary(c => c.Definition);
            var allInstances = (await instances.AllInstanceCountsAsync(me.Tenant, workflowDefinitionId, all.Definitions, ct)).ToDictionary(c => c.Definition);
            // A supervisor sees each monitored workflow (zeros included); a configurator every workflow with numbers or that they can raise.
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
