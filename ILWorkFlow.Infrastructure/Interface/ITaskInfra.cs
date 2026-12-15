using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Elsa's task manager for one caller; see TaskInfra.</summary>
public interface ITaskInfra
{
    /// <summary>Elsa's task list for the caller's scope with <paramref name="filter"/> added. For scope All a caller Elsa does
    /// not treat as a manager sees the tasks of <paramref name="monitoredDefinitions"/> only (403 when there are none).</summary>
    Task<(IReadOnlyList<UserTaskSummary> Items, string? NextCursor, int? TotalCount)> ListAsync(ClaimsPrincipal user, UserTaskQuery query,
        UserTaskQueryScopeKind scope, TaskFilter filter, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct);
    /// <summary>Per workflow definition: pending (open, unclaimed), assigned (held) and completed tasks. Mine: what I could
    /// claim, hold and completed; all: every task (configurator) or the monitored workflows' tasks (monitor).</summary>
    Task<IReadOnlyList<(string Definition, int Pending, int Assigned, int Completed)>> CountAsync(ClaimsPrincipal user, bool all,
        string? workflowDefinitionId, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct);
    Task<UserTaskDetail?> GetAsync(ClaimsPrincipal user, string taskId, CancellationToken ct);
    Task<UserTaskEventsResult?> GetEventsAsync(ClaimsPrincipal user, string taskId, string? cursor, int limit, CancellationToken ct);
    Task<UserTaskOperationResult> ClaimAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string operationId, CancellationToken ct);
    Task<UserTaskOperationResult> ReleaseAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string operationId, CancellationToken ct);
    Task<UserTaskOperationResult> AssignAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string userId, string reason, string operationId, CancellationToken ct);
    Task<UserTaskOperationResult> CompleteAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string operationId, string actionKey, JsonElement data, CancellationToken ct);
}
