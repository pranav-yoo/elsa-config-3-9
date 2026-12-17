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
    private static readonly UserTaskStatus[] Open = [UserTaskStatus.Unassigned, UserTaskStatus.Available],
        Held = [UserTaskStatus.Assigned], Done = [UserTaskStatus.Completed, UserTaskStatus.Completing];

    /// <summary>What Elsa's manager does for a list (scope from the access policy, then each task mapped for the caller), with
    /// our filter added inside Elsa's query. The scope means exactly what the dashboard count of the same name counts
    /// (<see cref="ViewAsync"/>); a status in <paramref name="query"/> replaces the scope's own.</summary>
    public async Task<(IReadOnlyList<UserTaskSummary> Items, int TotalCount)> ListAsync(ClaimsPrincipal user, UserTaskQuery query,
        TaskListScope scope, TaskFilter filter, IReadOnlyList<string> monitoredDefinitions, int pageNo, int pageSize,
        Func<IReadOnlyList<(string Id, string? InstanceId)>, CancellationToken, Task<IReadOnlyList<string>>>? reorder, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        var (elsaScope, statuses, scoped) = await ViewAsync(actor, scope, filter, monitoredDefinitions, ct)
            ?? throw new DomainException(ErrorCode.Forbidden, scope == TaskListScope.All
                ? "scope All needs a configurator, or a supervisor who monitors at least one workflow."
                : "This task list is not available to you.");
        query = query with { TenantId = actor.Subject.TenantId, Scope = elsaScope, Statuses = query.Statuses.Count > 0 ? query.Statuses : statuses };
        if (await elsaQuery.PageAsync(query, scoped, pageNo, pageSize, reorder, ct) is not { } page)
        {
            // Swagger preview (tasks in memory): Elsa's plain query with the nearest Elsa scope, without our extra filters or an
            // attribute sort.
            // shortcut: preview always returns the first page; it has no offset paging, and preview data is tiny.
            var kind = scope switch
            {
                TaskListScope.Available => UserTaskQueryScopeKind.Available,
                TaskListScope.Pending => UserTaskQueryScopeKind.Assigned,
                TaskListScope.Completed => UserTaskQueryScopeKind.History,
                _ => UserTaskQueryScopeKind.All,
            };
            var plain = await manager.QueryAsync(query with { Limit = pageSize, IncludeTotalCount = true }, kind, actor, ct);
            return (plain?.Items.ToList() ?? [], plain?.TotalCount ?? 0);
        }
        var items = new List<UserTaskSummary>();
        foreach (var task in page.Items) items.Add(await UserTaskModelMapper.ToSummaryAsync(task, actor, access, ct));
        return (items, page.Total);
    }

    public async Task<IReadOnlyList<(string Definition, int Available, int Pending, int Completed)>?> CountAsync(ClaimsPrincipal user, bool all,
        string? workflowDefinitionId, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        var query = new UserTaskQuery { TenantId = actor.Subject.TenantId, WorkflowDefinitionId = workflowDefinitionId };
        IReadOnlyDictionary<string, int> available, pending, completed;
        if (all)
        {
            if (await AllScopeAsync(actor, new TaskFilter(), monitoredDefinitions, ct) is not var (scope, filter)) return null;
            query = query with { Scope = scope };
            available = await elsaQuery.CountByDefinitionAsync(query with { Statuses = Open }, filter with { Unowned = true }, ct);
            pending = await elsaQuery.CountByDefinitionAsync(query with { Statuses = Held }, filter, ct);
            completed = await elsaQuery.CountByDefinitionAsync(query with { Statuses = Done }, filter, ct);
        }
        else
        {
            // Mine: the task list's Available, Pending and Completed. Correction tasks are the requester's own tickets, which
            // TaskService counts from our instances instead.
            var mine = new TaskFilter(ExceptTaskType: TicketReview.CorrectionTaskType);
            available = await CountViewAsync(TaskListScope.Available);
            pending = await CountViewAsync(TaskListScope.Pending);
            completed = await CountViewAsync(TaskListScope.Completed);

            async Task<IReadOnlyDictionary<string, int>> CountViewAsync(TaskListScope view) =>
                await ViewAsync(actor, view, mine, [], ct) is var (scope, statuses, filter)
                    ? await elsaQuery.CountByDefinitionAsync(query with { Scope = scope, Statuses = statuses }, filter, ct)
                    : new Dictionary<string, int>(); // a role that may not view tasks has none
        }
        return available.Keys.Union(pending.Keys).Union(completed.Keys).Order(StringComparer.Ordinal)
            .Select(d => (d, available.GetValueOrDefault(d), pending.GetValueOrDefault(d), completed.GetValueOrDefault(d))).ToList();
    }

    /// <summary>
    /// What a task-list scope (and the dashboard count of the same name) holds: Elsa's scope, the default statuses and our
    /// filter. Null when the user may not see it (no user-tasks:view, or All without being a configurator or supervisor).
    /// </summary>
    private async Task<(UserTaskQueryScope? Scope, UserTaskStatus[] Statuses, TaskFilter Filter)?> ViewAsync(UserTaskActor actor,
        TaskListScope view, TaskFilter filter, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        switch (view)
        {
            case TaskListScope.Available:
                return await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.Available, ct) is { } available ? (available, Open, filter) : null;
            case TaskListScope.Pending:
                return await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.Assigned, ct) is { } held ? (held, Held, filter) : null;
            case TaskListScope.Completed:
                // Elsa's History is every finished task I touched; Completed is only what I completed. Elsa's History scope is
                // asked for only as the permission check; the CompletedBy filter decides the tasks.
                return await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.History, ct) is null ? null
                    : (null, Done, filter with { CompletedBy = actor.Subject });
            default:
                return await AllScopeAsync(actor, filter, monitoredDefinitions, ct) is var (scope, all) ? (scope, [], all) : null;
        }
    }

    /// <summary>Scope All: an Elsa manager (configurator) sees every task; one grant of ours, a supervisor (a monitor whose role
    /// may view and assign) sees every task of the workflows they monitor (the grant TaskAccessPolicy gives for single tasks).
    /// Null for anyone else (approvers such as Agent or Viewer, requesters).</summary>
    private async Task<(UserTaskQueryScope? Scope, TaskFilter Filter)?> AllScopeAsync(UserTaskActor actor, TaskFilter filter,
        IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        if (await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.All, ct) is { IsManager: true } scope) return (scope, filter);
        if (monitoredDefinitions.Count == 0 || !actor.HasPermission("user-tasks", "view") || !actor.HasPermission("user-tasks", "assign")) return null;
        return (null, filter with { DefinitionIds = filter.DefinitionIds is { } asked ? [.. asked.Intersect(monitoredDefinitions)] : monitoredDefinitions });
    }

    public async Task<UserTaskDetail?> GetAsync(ClaimsPrincipal user, string taskId, CancellationToken ct) =>
        await manager.GetAsync("", taskId, await ActorAsync(user, ct), ct);

    /// <summary>Elsa pages events only by cursor, so every page is read (a task has a handful of events) and the caller
    /// slices the page it was asked for.</summary>
    public async Task<IReadOnlyList<UserTaskEventSummary>?> GetEventsAsync(ClaimsPrincipal user, string taskId, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        var all = new List<UserTaskEventSummary>();
        string? cursor = null;
        do
        {
            if (await manager.GetEventsAsync("", taskId, cursor!, 100, actor, ct) is not { } page) return null;
            all.AddRange(page.Items);
            cursor = page.NextCursor;
        } while (cursor is not null);
        return all;
    }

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
