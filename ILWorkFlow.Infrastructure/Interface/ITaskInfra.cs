using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Elsa's task manager for one caller; see TaskInfra.</summary>
public interface ITaskInfra
{
    Task<UserTaskQueryResultDto> QueryAsync(ClaimsPrincipal user, UserTaskQuery query, UserTaskQueryScopeKind scope, CancellationToken ct);
    Task<UserTaskDetail?> GetAsync(ClaimsPrincipal user, string taskId, CancellationToken ct);
    Task<UserTaskEventsResult?> GetEventsAsync(ClaimsPrincipal user, string taskId, string? cursor, int limit, CancellationToken ct);
    Task<UserTaskOperationResult> ClaimAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string? operationId, CancellationToken ct);
    Task<UserTaskOperationResult> ReleaseAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string? operationId, CancellationToken ct);
    Task<UserTaskOperationResult> AssignAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string userId, string reason, string? operationId, CancellationToken ct);
    Task<UserTaskOperationResult> CompleteAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string? operationId, string actionKey, JsonElement data, CancellationToken ct);
}
