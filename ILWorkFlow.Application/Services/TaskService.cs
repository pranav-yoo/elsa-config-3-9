using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;

namespace ILWorkFlow.Application.Services;

/// <summary>Task commands and reads for the caller. Elsa applies its own access rules through <see cref="ITaskInfra"/>;
/// this adds ours: review attributes only travel through the workflow-instances API, so every change leaves an audit row.</summary>
public sealed class TaskService(ITaskInfra tasks)
{
    private static readonly JsonElement EmptyData = JsonSerializer.SerializeToElement(new { });

    public Task<UserTaskQueryResultDto?> ListAsync(ClaimsPrincipal user, UserTaskQueryScopeKind scope, UserTaskStatus? status, string? workflowInstanceId,
        string? cursor, int limit, bool includeTotalCount, CancellationToken ct) =>
        tasks.QueryAsync(user, new UserTaskQuery
        {
            Limit = Math.Clamp(limit, 1, 100), Cursor = cursor, WorkflowInstanceId = workflowInstanceId, IncludeTotalCount = includeTotalCount,
            Statuses = status is { } s ? [s] : [], Sort = "created", Descending = true
        }, scope, ct);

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
            throw Errors.Validation("Review decisions take no attributes here; use POST /api/v1/workflow-instances/{instance_number}/actions.");
        return tasks.CompleteAsync(user, taskId, request.ExpectedRevision!.Value, request.OperationId, request.ActionKey!, request.Data ?? EmptyData, ct);
    }
}
