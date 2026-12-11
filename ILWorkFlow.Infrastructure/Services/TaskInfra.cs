using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Workflows;

namespace ILWorkFlow.Infrastructure.Services;

/// <summary>Elsa's <see cref="IUserTaskManager"/> for the calling user. Elsa applies the access rules (candidates, owner,
/// revisions, form validation).</summary>
public sealed class TaskInfra(IUserTaskManager manager, IUserTaskIdentityResolver identities, IUserTaskParticipantDirectory people) : ITaskInfra
{
    public async Task<UserTaskQueryResultDto> QueryAsync(ClaimsPrincipal user, UserTaskQuery query, UserTaskQueryScopeKind scope, CancellationToken ct) =>
        await manager.QueryAsync(query, scope, await ActorAsync(user, ct), ct);

    public async Task<UserTaskDetail?> GetAsync(ClaimsPrincipal user, string taskId, CancellationToken ct) =>
        await manager.GetAsync("", taskId, await ActorAsync(user, ct), ct);

    public async Task<UserTaskEventsResult?> GetEventsAsync(ClaimsPrincipal user, string taskId, string? cursor, int limit, CancellationToken ct) =>
        await manager.GetEventsAsync("", taskId, cursor!, limit, await ActorAsync(user, ct), ct);

    public async Task<UserTaskOperationResult> ClaimAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string? operationId, CancellationToken ct) =>
        await manager.ClaimAsync("", taskId, new(expectedRevision, operationId), await ActorAsync(user, ct), ct);

    public async Task<UserTaskOperationResult> ReleaseAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string? operationId, CancellationToken ct) =>
        await manager.ReleaseAsync("", taskId, new(expectedRevision, operationId), await ActorAsync(user, ct), ct);

    /// <summary>Elsa stores the new owner as given, so the display name is looked up first.</summary>
    public async Task<UserTaskOperationResult> AssignAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string userId, string reason, string? operationId, CancellationToken ct)
    {
        var assignee = (await people.ResolveDisplayNamesAsync([TicketState.User(userId)], ct)).Single();
        return await manager.AssignAsync("", taskId, new(expectedRevision, assignee, reason, operationId), await ActorAsync(user, ct), ct);
    }

    public async Task<UserTaskOperationResult> CompleteAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string? operationId, string actionKey, JsonElement data, CancellationToken ct) =>
        await manager.CompleteAsync("", taskId, new(expectedRevision, operationId, actionKey, data), await ActorAsync(user, ct), ct);

    private async Task<UserTaskActor> ActorAsync(ClaimsPrincipal user, CancellationToken ct) =>
        await identities.ResolveAsync(user, ct) ?? throw new DomainException(ErrorCode.Forbidden, "Unknown task user.");
}
