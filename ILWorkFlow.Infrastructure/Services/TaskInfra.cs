using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.UserTasks.Services;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;
using ILWorkFlow.Infrastructure.Workflows;

namespace ILWorkFlow.Infrastructure.Services;

/// <summary>Elsa's <see cref="IUserTaskManager"/> for the calling user. Elsa applies the access rules (candidates, owner,
/// revisions, form validation).</summary>
public sealed class TaskInfra(IUserTaskManager manager, IUserTaskIdentityResolver identities, IUserTaskParticipantDirectory people,
    IUserTaskAccessPolicy access, ElsaTaskQuery elsaQuery) : ITaskInfra
{
    /// <summary>What Elsa's manager does for a list (scope from the access policy, then each task mapped for the caller), with
    /// our filter added inside Elsa's query, and one grant of ours: scope All for a monitor who is not an Elsa manager means
    /// every task of the workflows they monitor (the same grant TaskAccessPolicy gives for single tasks).</summary>
    public async Task<(IReadOnlyList<UserTaskSummary> Items, string? NextCursor, int? TotalCount)> ListAsync(ClaimsPrincipal user, UserTaskQuery query,
        UserTaskQueryScopeKind scope, TaskFilter filter, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        var elsaScope = await access.CreateScopeAsync(actor, scope, ct);
        if (scope == UserTaskQueryScopeKind.All && elsaScope is not { IsManager: true })
        {
            if (monitoredDefinitions.Count == 0 || !actor.HasPermission("user-tasks", "view"))
                throw new DomainException(ErrorCode.Forbidden, "scope all needs a configurator, or a user who monitors at least one workflow.");
            elsaScope = null; // no Elsa restriction: the monitored workflows are the restriction
            filter = filter with { DefinitionIds = filter.DefinitionIds is { } asked ? [.. asked.Intersect(monitoredDefinitions)] : monitoredDefinitions };
        }
        else if (elsaScope is null) throw new DomainException(ErrorCode.Forbidden, "This task list is not available to you.");

        query = query with { TenantId = actor.Subject.TenantId, Scope = elsaScope };
        if (await elsaQuery.PageAsync(query, filter, ct) is not { } page)
        {
            // Swagger preview (tasks in memory): Elsa's plain query, without our extra filters.
            var plain = await manager.QueryAsync(query, scope, actor, ct);
            return (plain?.Items.ToList() ?? [], plain?.NextCursor, plain?.TotalCount);
        }
        var items = new List<UserTaskSummary>();
        foreach (var task in page.Items) items.Add(await UserTaskModelMapper.ToSummaryAsync(task, actor, access, ct));
        return (items, page.NextCursor, page.TotalCount);
    }

    public async Task<UserTaskDetail?> GetAsync(ClaimsPrincipal user, string taskId, CancellationToken ct) =>
        await manager.GetAsync("", taskId, await ActorAsync(user, ct), ct);

    public async Task<UserTaskEventsResult?> GetEventsAsync(ClaimsPrincipal user, string taskId, string? cursor, int limit, CancellationToken ct) =>
        await manager.GetEventsAsync("", taskId, cursor!, limit, await ActorAsync(user, ct), ct);

    public async Task<UserTaskOperationResult> ClaimAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string operationId, CancellationToken ct) =>
        await manager.ClaimAsync("", taskId, new(expectedRevision, operationId), await ActorAsync(user, ct), ct);

    public async Task<UserTaskOperationResult> ReleaseAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string operationId, CancellationToken ct) =>
        await manager.ReleaseAsync("", taskId, new(expectedRevision, operationId), await ActorAsync(user, ct), ct);

    /// <summary>Elsa stores the new owner as given, so the display name is looked up first.</summary>
    public async Task<UserTaskOperationResult> AssignAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string userId, string reason, string operationId, CancellationToken ct)
    {
        var assignee = (await people.ResolveDisplayNamesAsync([TicketState.User(userId)], ct)).Single();
        return await manager.AssignAsync("", taskId, new(expectedRevision, assignee, reason, operationId), await ActorAsync(user, ct), ct);
    }

    public async Task<UserTaskOperationResult> CompleteAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string operationId, string actionKey, JsonElement data, CancellationToken ct) =>
        await manager.CompleteAsync("", taskId, new(expectedRevision, operationId, actionKey, data), await ActorAsync(user, ct), ct);

    private async Task<UserTaskActor> ActorAsync(ClaimsPrincipal user, CancellationToken ct) =>
        await identities.ResolveAsync(user, ct) ?? throw new DomainException(ErrorCode.Forbidden, "Unknown task user.");
}
