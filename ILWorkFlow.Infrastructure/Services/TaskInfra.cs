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

    /// <summary>Tasks in these statuses offer no actions: Elsa lists them from the stage and the caller's permissions, whatever the status.</summary>
    private static readonly string[] Ended = [nameof(UserTaskStatus.Completed), nameof(UserTaskStatus.Cancelled), nameof(UserTaskStatus.TimedOut)];

    public async Task<IReadOnlyList<string>> InstanceIdsAsync(ClaimsPrincipal user, TaskListScope scope, IReadOnlyList<string>? everyones,
        UserTaskStatus? status, string? workflowDefinitionId, CancellationToken ct)
    {
        var (query, filter) = await TasksOfAsync(await ActorAsync(user, ct), scope, everyones, status, ct);
        return await elsaQuery.InstanceIdsAsync(query with { WorkflowDefinitionId = workflowDefinitionId }, filter, ct);
    }

    public async Task<IReadOnlyDictionary<string, UserTaskSummary>> CurrentTasksAsync(ClaimsPrincipal user, TaskListScope scope, IReadOnlyList<string>? everyones,
        UserTaskStatus? status, IReadOnlyDictionary<string, string> instances, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        var (query, filter) = await TasksOfAsync(actor, scope, everyones, status, ct);
        var tasks = await elsaQuery.PickAsync(query, filter with { ElsaInstanceIds = [.. instances.Keys] },
            keys => keys.GroupBy(k => k.InstanceId).Select(g => CurrentTask.Of(g, instances[g.Key], actor.Subject.Id).Id), ct);
        var current = new Dictionary<string, UserTaskSummary>();
        foreach (var task in tasks)
        {
            var item = await UserTaskModelMapper.ToSummaryAsync(task, actor, access, ct);
            current[item.WorkflowInstanceId!] = Ended.Contains(item.Status) ? item with { AllowedActions = [] } : item;
        }
        return current;
    }

    /// <summary>The tasks a list row is about. Available and Pending: exactly those the dashboard count of that name counts
    /// (<see cref="ViewAsync"/>, <see cref="EveryoneViewAsync"/>). The other scopes are about the instance: any of its tasks.</summary>
    private async Task<(UserTaskQuery Query, TaskFilter Filter)> TasksOfAsync(UserTaskActor actor, TaskListScope scope, IReadOnlyList<string>? everyones,
        UserTaskStatus? status, CancellationToken ct)
    {
        var query = new UserTaskQuery { TenantId = actor.Subject.TenantId, Statuses = status is { } asked ? [asked] : [] };
        if (scope is not (TaskListScope.Available or TaskListScope.Pending))
            return everyones is null || actor.HasPermission("user-tasks", "view") ? (query, new TaskFilter())
                : throw new DomainException(ErrorCode.Forbidden, "This task list is not available to you.");
        var (elsaScope, statuses, filter) = await (everyones is null
                ? EveryoneViewAsync(actor, scope, new TaskFilter(), [], ct)
                : ViewAsync(actor, scope, everyones.Count == 0 ? new TaskFilter() : new TaskFilter(OrDefinitionIds: everyones, Unowned: scope == TaskListScope.Available), ct))
            ?? throw new DomainException(ErrorCode.Forbidden, "This task list is not available to you.");
        return (query with { Scope = elsaScope, Statuses = status is null ? statuses : query.Statuses }, filter);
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
            await ViewAsync(actor, view, new TaskFilter(), ct) is var (scope, statuses, filter)
                ? await elsaQuery.CountByDefinitionAsync(query with { Scope = scope, Statuses = statuses }, filter, ct)
                : new Dictionary<string, int>(); // a role that may not view tasks has none
    }

    public async Task<(IReadOnlyList<(string Definition, int Available, int Pending)> Counts, IReadOnlyList<string>? Definitions)?> CountAllAsync(
        ClaimsPrincipal user, string? workflowDefinitionId, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        if (await AllScopeAsync(actor, new TaskFilter(), monitoredDefinitions, ct) is not var (_, all)) return null;
        // The task list's Available and Pending, so a count and its list always agree.
        return (Join(await CountViewAsync(TaskListScope.Available), await CountViewAsync(TaskListScope.Pending)),
            all.DefinitionIds?.ToList()); // DefinitionIds: a supervisor's monitored workflows

        async Task<IReadOnlyDictionary<string, int>> CountViewAsync(TaskListScope view)
        {
            var (scope, statuses, filter) = (await EveryoneViewAsync(actor, view, new TaskFilter(), monitoredDefinitions, ct))!.Value;
            return await elsaQuery.CountByDefinitionAsync(new UserTaskQuery
                { TenantId = actor.Subject.TenantId, Scope = scope, Statuses = statuses, WorkflowDefinitionId = workflowDefinitionId }, filter, ct);
        }
    }

    public async Task<IReadOnlyList<string>?> EveryonesDefinitionsAsync(ClaimsPrincipal user, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct) =>
        await AllScopeAsync(await ActorAsync(user, ct), new TaskFilter(), monitoredDefinitions, ct) is var (_, filter) ? filter.DefinitionIds?.ToList() : [];

    public async Task<(IReadOnlyList<string> WorkedOn, IReadOnlyList<string> Holding)> MyInstancesAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        // Someone Elsa does not know as a task user has worked on no task; their own raised instances still count.
        if (await identities.ResolveAsync(user, ct) is not { } actor) return ([], []);
        var query = new UserTaskQuery { TenantId = actor.Subject.TenantId };
        // A task I asked to complete that did complete (a refused completion leaves the task open for someone else).
        var workedOn = await elsaQuery.InstanceIdsAsync(query with { Statuses = [UserTaskStatus.Completed, UserTaskStatus.Completing] },
            new TaskFilter(CompletedBy: actor.Subject), ct);
        var holding = await ViewAsync(actor, TaskListScope.Pending, new TaskFilter(), ct) is var (scope, statuses, filter)
            ? await elsaQuery.InstanceIdsAsync(query with { Scope = scope, Statuses = statuses }, filter, ct)
            : [];
        return (workedOn, holding);
    }

    private static IReadOnlyList<(string Definition, int Available, int Pending)> Join(IReadOnlyDictionary<string, int> available,
        IReadOnlyDictionary<string, int> pending) =>
        available.Keys.Union(pending.Keys).Order(StringComparer.Ordinal)
            .Select(d => (d, available.GetValueOrDefault(d), pending.GetValueOrDefault(d))).ToList();

    /// <summary>
    /// What scope Available or Pending (and the dashboard count of the same name) holds of the user's own work: Elsa's scope, the default
    /// statuses and our filter. Null when the user may not see it (no user-tasks:view).
    /// </summary>
    private async Task<(UserTaskQueryScope? Scope, UserTaskStatus[] Statuses, TaskFilter Filter)?> ViewAsync(UserTaskActor actor,
        TaskListScope view, TaskFilter filter, CancellationToken ct)
    {
        switch (view)
        {
            case TaskListScope.Available:
                return await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.Available, ct) is { } available ? (available, Open, filter) : null;
            case TaskListScope.Pending:
                return await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.Assigned, ct) is { } held ? (held, Held, filter) : null;
            default:
                throw new ArgumentOutOfRangeException(nameof(view), view, "Only Available and Pending are about tasks.");
        }
    }

    /// <summary>The same for everyone's work. Null for anyone who may see only their own (<see cref="AllScopeAsync"/>).</summary>
    private async Task<(UserTaskQueryScope? Scope, UserTaskStatus[] Statuses, TaskFilter Filter)?> EveryoneViewAsync(UserTaskActor actor,
        TaskListScope view, TaskFilter filter, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        if (await AllScopeAsync(actor, filter, monitoredDefinitions, ct) is not var (scope, all)) return null;
        return view switch
        {
            TaskListScope.Available => (scope, Open, all with { Unowned = true }),
            TaskListScope.Pending => (scope, Held, all),
            _ => throw new ArgumentOutOfRangeException(nameof(view), view, "Only Available and Pending are about tasks."),
        };
    }

    /// <summary>Everyone's work: an Elsa manager (configurator) sees every task; one grant of ours, a monitor whose role may view tasks
    /// sees every task of the workflows they monitor (the grant TaskAccessPolicy gives for single tasks). Seeing is all it
    /// grants: acting still needs the role's permission (assign, cancel) or, to claim, a stage group. Null for anyone else.</summary>
    private async Task<(UserTaskQueryScope? Scope, TaskFilter Filter)?> AllScopeAsync(UserTaskActor actor, TaskFilter filter,
        IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        if (await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.All, ct) is { IsManager: true } scope) return (scope, filter);
        if (monitoredDefinitions.Count == 0 || !actor.HasPermission("user-tasks", "view")) return null;
        return (null, filter with { DefinitionIds = filter.DefinitionIds is { } asked ? [.. asked.Intersect(monitoredDefinitions)] : monitoredDefinitions });
    }

    public async Task<UserTaskDetail?> GetAsync(ClaimsPrincipal user, string taskId, CancellationToken ct)
    {
        var task = await manager.GetAsync("", taskId, await ActorAsync(user, ct), ct);
        return task is not null && Ended.Contains(task.Status)
            ? task with { AllowedActions = [], Actions = [], Form = task.Form is { } form ? form with { Actions = [] } : null }
            : task;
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
