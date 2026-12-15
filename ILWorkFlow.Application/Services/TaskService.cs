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
public sealed class TaskService(ITaskInfra tasks, IWorkflowInstanceInfra instances, IDashboardLayoutInfra layouts, IAttributeConfigurationLookup attributeConfigurations)
{
    private static readonly JsonElement EmptyData = JsonSerializer.SerializeToElement(new { });

    private static readonly UserTaskQueryScopeKind[] Scopes =
        [UserTaskQueryScopeKind.Assigned, UserTaskQueryScopeKind.Available, UserTaskQueryScopeKind.History, UserTaskQueryScopeKind.All];

    /// <summary>The caller's tasks, newest first, each with its workflow instance number and dashboard attributes.</summary>
    public async Task<TaskListPage> ListAsync(ClaimsPrincipal user, TaskListRequest request, CancellationToken ct)
    {
        var scope = Parse(request.Scope ?? "assigned", Scopes, "scope", "assigned, available, history or all");
        UserTaskStatus? status = request.Status is { Length: > 0 } text ? Parse(text, Enum.GetValues<UserTaskStatus>(), "status", "an Elsa task status") : null;
        if (request.CreatedFrom > request.CreatedTo) throw Errors.Validation("created_from must not be after created_to.");
        await new InstanceSearchRequestValidator().ValidateAndThrowAsync(new InstanceSearchRequest(request.Filters), ct);

        var me = Caller.From(user);
        var filter = new TaskFilter(CreatedFrom: request.CreatedFrom, CreatedTo: request.CreatedTo);
        if (!string.IsNullOrWhiteSpace(request.InstanceNumber) || request.Filters is { Count: > 0 })
            filter = filter with
            {
                ElsaInstanceIds = await instances.ElsaInstanceIdsAsync(me.Tenant, request.WorkflowDefinitionId, request.InstanceNumber, request.Filters, ct)
            };
        var monitored = scope == UserTaskQueryScopeKind.All ? await instances.MonitoredDefinitionsAsync(me, ct) : [];
        var query = new UserTaskQuery
        {
            Limit = Math.Clamp(request.Limit, 1, 100), Cursor = request.Cursor, IncludeTotalCount = request.IncludeTotalCount,
            Statuses = status is { } s ? [s] : [], Sort = "created", Descending = true,
            WorkflowDefinitionId = request.WorkflowDefinitionId, WorkflowInstanceId = request.WorkflowInstanceId,
            TaskType = request.StageKey is { Length: > 0 } stage ? TicketReview.StageTaskType(stage) : null,
        };
        var (items, nextCursor, total) = await tasks.ListAsync(user, query, scope, filter, monitored, ct);
        return new(await WithInstanceDataAsync(me, items, ct), nextCursor, total);
    }

    /// <summary>Task counts per workflow. scope mine (default): what I could claim, hold and completed; all: every task
    /// (configurator) or the tasks of the workflows I monitor.</summary>
    public async Task<DashboardCount> CountAsync(ClaimsPrincipal user, string? scope, string? workflowDefinitionId, CancellationToken ct)
    {
        var all = (scope ?? "mine").ToLowerInvariant() switch
        {
            "mine" => false,
            "all" => true,
            _ => throw Errors.Validation("scope must be mine or all."),
        };
        var monitored = all ? await instances.MonitoredDefinitionsAsync(Caller.From(user), ct) : [];
        var counts = await tasks.CountAsync(user, all, workflowDefinitionId, monitored, ct);
        return new(counts.Select(c => new WorkflowTaskCount(c.Definition, c.Definition, c.Pending, c.Assigned, c.Completed)).ToList());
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

    private static T Parse<T>(string text, IEnumerable<T> allowed, string field, string expected) where T : struct, Enum =>
        !int.TryParse(text, out _) && Enum.TryParse<T>(text, ignoreCase: true, out var value) && allowed.Contains(value)
            ? value
            : throw Errors.Validation($"{field} must be {expected}.");

    public async Task<UserTaskDetail> GetAsync(ClaimsPrincipal user, string taskId, CancellationToken ct) =>
        await tasks.GetAsync(user, taskId, ct) ?? throw new DomainException(ErrorCode.NotFound, "Task not found.");

    public async Task<UserTaskEventsResult> GetEventsAsync(ClaimsPrincipal user, string taskId, string? cursor, int limit, CancellationToken ct) =>
        await tasks.GetEventsAsync(user, taskId, cursor, Math.Clamp(limit, 1, 100), ct) ?? throw new DomainException(ErrorCode.NotFound, "Task not found.");

    public Task<UserTaskOperationResult> ClaimAsync(ClaimsPrincipal user, string taskId, TaskCommandRequest request, CancellationToken ct) =>
        tasks.ClaimAsync(user, taskId, request.ExpectedRevision!.Value, request.OperationId, ct);

    public Task<UserTaskOperationResult> ReleaseAsync(ClaimsPrincipal user, string taskId, TaskCommandRequest request, CancellationToken ct) =>
        tasks.ReleaseAsync(user, taskId, request.ExpectedRevision!.Value, request.OperationId, ct);

    public Task<UserTaskOperationResult> AssignAsync(ClaimsPrincipal user, string taskId, AssignTaskRequest request, CancellationToken ct) =>
        tasks.AssignAsync(user, taskId, request.ExpectedRevision!.Value, request.UserId!, request.Reason!, request.OperationId, ct);

    /// <summary>Press a task button. Elsa validates the data with the task's form provider.</summary>
    public Task<UserTaskOperationResult> CompleteAsync(ClaimsPrincipal user, string taskId, CompleteTaskRequest request, CancellationToken ct)
    {
        // A review that changes the routing attributes must leave an audit row: only the workflow-instances API sends them.
        if (request.Data is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty("attributes", out _)
            && !string.Equals(request.ActionKey, TaskActionKeys.Resubmit, StringComparison.OrdinalIgnoreCase))
            throw Errors.Validation("Review decisions take no attributes here; use POST /api/v1/instance-management/actions.");
        return tasks.CompleteAsync(user, taskId, request.ExpectedRevision!.Value, request.OperationId, request.ActionKey!, request.Data ?? EmptyData, ct);
    }
}
