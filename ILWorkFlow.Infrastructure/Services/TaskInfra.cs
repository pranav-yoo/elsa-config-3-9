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
    private static readonly UserTaskStatus[] Open = [UserTaskStatus.Unassigned, UserTaskStatus.Available], Held = [UserTaskStatus.Assigned];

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
                ? "scope All needs a configurator, or a monitor (with user-tasks:view) of at least one workflow."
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
                _ => UserTaskQueryScopeKind.All,
            };
            var plain = await manager.QueryAsync(query with { Limit = pageSize, IncludeTotalCount = true }, kind, actor, ct);
            return (plain?.Items.ToList() ?? [], plain?.TotalCount ?? 0);
        }
        var items = new List<UserTaskSummary>();
        foreach (var task in page.Items) items.Add(await UserTaskModelMapper.ToSummaryAsync(task, actor, access, ct));
        return (items, page.Total);
    }

    public async Task<IReadOnlyList<(string Definition, int Available, int Pending)>> CountMineAsync(ClaimsPrincipal user,
        string? workflowDefinitionId, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        var query = new UserTaskQuery { TenantId = actor.Subject.TenantId, WorkflowDefinitionId = workflowDefinitionId };
        // The task list's Available and Pending, so a count and its list always agree.
        var available = await CountViewAsync(TaskListScope.Available);
        var pending = await CountViewAsync(TaskListScope.Pending);
        return Join(available, pending);

        async Task<IReadOnlyDictionary<string, int>> CountViewAsync(TaskListScope view) =>
            await ViewAsync(actor, view, new TaskFilter(), [], ct) is var (scope, statuses, filter)
                ? await elsaQuery.CountByDefinitionAsync(query with { Scope = scope, Statuses = statuses }, filter, ct)
                : new Dictionary<string, int>(); // a role that may not view tasks has none
    }

    public async Task<(IReadOnlyList<(string Definition, int Available, int Pending)> Counts, IReadOnlyList<string>? Definitions)?> CountAllAsync(
        ClaimsPrincipal user, string? workflowDefinitionId, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        if (await AllScopeAsync(actor, new TaskFilter(), monitoredDefinitions, ct) is not var (scope, filter)) return null;
        var query = new UserTaskQuery { TenantId = actor.Subject.TenantId, Scope = scope, WorkflowDefinitionId = workflowDefinitionId };
        var available = await elsaQuery.CountByDefinitionAsync(query with { Statuses = Open }, filter with { Unowned = true }, ct);
        var pending = await elsaQuery.CountByDefinitionAsync(query with { Statuses = Held }, filter, ct);
        return (Join(available, pending), filter.DefinitionIds?.ToList()); // DefinitionIds: a supervisor's monitored workflows
    }

    public async Task<(IReadOnlyList<string> WorkedOn, IReadOnlyList<string> Holding)> MyInstancesAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        // Someone Elsa does not know as a task user has worked on no task; their own raised instances still count.
        if (await identities.ResolveAsync(user, ct) is not { } actor) return ([], []);
        var query = new UserTaskQuery { TenantId = actor.Subject.TenantId };
        // A task I asked to complete that did complete (a refused completion leaves the task open for someone else).
        var workedOn = await elsaQuery.InstanceIdsAsync(query with { Statuses = [UserTaskStatus.Completed, UserTaskStatus.Completing] },
            new TaskFilter(CompletedBy: actor.Subject), ct);
        var holding = await ViewAsync(actor, TaskListScope.Pending, new TaskFilter(), [], ct) is var (scope, statuses, filter)
            ? await elsaQuery.InstanceIdsAsync(query with { Scope = scope, Statuses = statuses }, filter, ct)
            : [];
        return (workedOn, holding);
    }

    private static IReadOnlyList<(string Definition, int Available, int Pending)> Join(IReadOnlyDictionary<string, int> available,
        IReadOnlyDictionary<string, int> pending) =>
        available.Keys.Union(pending.Keys).Order(StringComparer.Ordinal)
            .Select(d => (d, available.GetValueOrDefault(d), pending.GetValueOrDefault(d))).ToList();

    /// <summary>
    /// What a task-list scope (and the dashboard count of the same name) holds: Elsa's scope, the default statuses and our
    /// filter. Null when the user may not see it (no user-tasks:view, or All without being a configurator or a monitor).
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
            default:
                return await AllScopeAsync(actor, filter, monitoredDefinitions, ct) is var (scope, all) ? (scope, [], all) : null;
        }
    }

    /// <summary>Scope All: an Elsa manager (configurator) sees every task; one grant of ours, a monitor whose role may view tasks
    /// sees every task of the workflows they monitor (the grant TaskAccessPolicy gives for single tasks). Seeing is all it
    /// grants: acting still needs the role's permission (assign, cancel) or, to claim, a stage group. Null for anyone else.</summary>
    private async Task<(UserTaskQueryScope? Scope, TaskFilter Filter)?> AllScopeAsync(UserTaskActor actor, TaskFilter filter,
        IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        if (await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.All, ct) is { IsManager: true } scope) return (scope, filter);
        if (monitoredDefinitions.Count == 0 || !actor.HasPermission("user-tasks", "view")) return null;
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
