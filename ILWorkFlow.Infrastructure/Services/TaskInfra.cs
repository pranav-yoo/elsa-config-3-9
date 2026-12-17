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
        (var elsaScope, filter) = await ScopeAsync(actor, scope, filter, monitoredDefinitions, ct);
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

    public async Task<IReadOnlyList<(string Definition, int Available, int Pending, int Completed)>> CountAsync(ClaimsPrincipal user, bool all,
        string? workflowDefinitionId, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        var tenant = actor.Subject.TenantId;
        UserTaskStatus[] open = [UserTaskStatus.Unassigned, UserTaskStatus.Available], done = [UserTaskStatus.Completed, UserTaskStatus.Completing];
        IReadOnlyDictionary<string, int> available, pending, completed;
        if (all)
        {
            var (scope, filter) = await ScopeAsync(actor, UserTaskQueryScopeKind.All, new TaskFilter(), monitoredDefinitions, ct);
            var query = new UserTaskQuery { TenantId = tenant, Scope = scope, WorkflowDefinitionId = workflowDefinitionId };
            available = await elsaQuery.CountByDefinitionAsync(query with { Statuses = open }, filter with { Unowned = true }, null, ct);
            pending = await elsaQuery.CountByDefinitionAsync(query with { Statuses = [UserTaskStatus.Assigned] }, filter, null, ct);
            completed = await elsaQuery.CountByDefinitionAsync(query with { Statuses = done }, filter, null, ct);
        }
        else
        {
            // Mine: what I could claim, what I hold, what I completed (not Elsa's history: that is every task I touched).
            // Correction tasks are the requester's own tickets, which TaskService counts from our instances instead.
            var query = new UserTaskQuery { TenantId = tenant, WorkflowDefinitionId = workflowDefinitionId };
            var mine = new TaskFilter(ExceptTaskType: TicketReview.CorrectionTaskType);
            available = await elsaQuery.CountByDefinitionAsync(query with
                { Statuses = open, Scope = await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.Available, ct) }, mine, null, ct);
            pending = await elsaQuery.CountByDefinitionAsync(query with
                { Statuses = [UserTaskStatus.Assigned], Scope = await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.Assigned, ct) }, mine, null, ct);
            completed = await elsaQuery.CountByDefinitionAsync(query with { Statuses = done }, mine, actor.Subject, ct);
        }
        return available.Keys.Union(pending.Keys).Union(completed.Keys).Order(StringComparer.Ordinal)
            .Select(d => (d, available.GetValueOrDefault(d), pending.GetValueOrDefault(d), completed.GetValueOrDefault(d))).ToList();
    }

    /// <summary>The Elsa scope for <paramref name="kind"/>, and one grant of ours: All for a supervisor (a monitor whose role may
    /// assign) who is not an Elsa manager
    /// means no Elsa restriction but only the workflows they monitor (the grant TaskAccessPolicy gives for single tasks).</summary>
    private async Task<(UserTaskQueryScope? Scope, TaskFilter Filter)> ScopeAsync(UserTaskActor actor, UserTaskQueryScopeKind kind, TaskFilter filter,
        IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        var scope = await access.CreateScopeAsync(actor, kind, ct);
        if (kind == UserTaskQueryScopeKind.All && scope is not { IsManager: true })
        {
            // A supervisor: a monitor whose role may assign tasks. Approvers (Agent, Viewer) use assigned/available/history.
            if (monitoredDefinitions.Count == 0 || !actor.HasPermission("user-tasks", "view") || !actor.HasPermission("user-tasks", "assign"))
                throw new DomainException(ErrorCode.Forbidden, "scope all needs a configurator, or a supervisor who monitors at least one workflow.");
            return (null, filter with { DefinitionIds = filter.DefinitionIds is { } asked ? [.. asked.Intersect(monitoredDefinitions)] : monitoredDefinitions });
        }
        return scope is null ? throw new DomainException(ErrorCode.Forbidden, "This task list is not available to you.") : (scope, filter);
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

    private async Task<UserTaskActor> ActorAsync(ClaimsPrincipal user, CancellationToken ct) =>
        await identities.ResolveAsync(user, ct) ?? throw new DomainException(ErrorCode.Forbidden, "Unknown task user.");
}
