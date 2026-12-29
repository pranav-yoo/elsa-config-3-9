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

    public async Task<IReadOnlyList<string>> InstanceIdsAsync(ClaimsPrincipal user, TaskListScope scope, UserTaskStatus? status, string? workflowDefinitionId, CancellationToken ct)
    {
        var (query, filter) = await TasksOfAsync(await ActorAsync(user, ct), scope, status, ct);
        return await elsaQuery.InstanceIdsAsync(query with { WorkflowDefinitionId = workflowDefinitionId }, filter, ct);
    }

    public async Task<IReadOnlyDictionary<string, UserTaskSummary>> CurrentTasksAsync(ClaimsPrincipal user, TaskListScope scope, UserTaskStatus? status, IReadOnlyDictionary<string, string> instances, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        var (query, filter) = await TasksOfAsync(actor, scope, status, ct);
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

    /// <summary>The tasks a list row is about. Available and Pending: exactly the caller's own that the dashboard count of that name
    /// counts (<see cref="ViewAsync"/>). The other scopes are about the instance: any of its tasks.</summary>
    private async Task<(UserTaskQuery Query, TaskFilter Filter)> TasksOfAsync(UserTaskActor actor, TaskListScope scope, UserTaskStatus? status, CancellationToken ct)
    {
        if (!actor.HasPermission("user-tasks", "view")) throw new DomainException(ErrorCode.Forbidden, "This task list is not available to you.");
        var query = new UserTaskQuery { TenantId = actor.Subject.TenantId, Statuses = status is { } asked ? [asked] : [] };
        if (scope is not (TaskListScope.Available or TaskListScope.Pending)) return (query, new TaskFilter());
        var (elsaScope, statuses) = await ViewAsync(actor, scope, ct) ?? throw new DomainException(ErrorCode.Forbidden, "This task list is not available to you.");
        return (query with { Scope = elsaScope, Statuses = status is null ? statuses : query.Statuses }, new TaskFilter());
    }

    public async Task<IReadOnlyList<(string Definition, int Available, int Pending)>> CountMineAsync(ClaimsPrincipal user,
        string? workflowDefinitionId, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        var query = new UserTaskQuery { TenantId = actor.Subject.TenantId, WorkflowDefinitionId = workflowDefinitionId };
        // The task list's Available and Pending, so a count and its list always agree.
        var available = await CountViewAsync(TaskListScope.Available);
        var pending = await CountViewAsync(TaskListScope.Pending);
        return available.Keys.Union(pending.Keys).Select(d => (d, available.GetValueOrDefault(d), pending.GetValueOrDefault(d))).ToList();

        async Task<IReadOnlyDictionary<string, int>> CountViewAsync(TaskListScope view) =>
            await ViewAsync(actor, view, ct) is var (scope, statuses)
                ? await elsaQuery.CountByDefinitionAsync(query with { Scope = scope, Statuses = statuses }, new TaskFilter(), ct)
                : new Dictionary<string, int>(); // a role that may not view tasks has none
    }

    /// <summary>An Elsa manager (configurator) sees everyone's work; one grant of ours, a monitor whose role may view tasks sees it in the
    /// workflows they monitor (the grant TaskAccessPolicy gives for single tasks). Seeing is all it grants: acting still needs the
    /// role's permission (assign, cancel) or, to claim, a stage group.</summary>
    public async Task<IReadOnlyList<string>?> EveryonesDefinitionsAsync(ClaimsPrincipal user, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct)
    {
        var actor = await ActorAsync(user, ct);
        if (await access.CreateScopeAsync(actor, UserTaskQueryScopeKind.All, ct) is { IsManager: true }) return null;
        return actor.HasPermission("user-tasks", "view") ? monitoredDefinitions : [];
    }

    public async Task<(IReadOnlyList<string> WorkedOn, IReadOnlyList<string> Waiting)> MyInstancesAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        // Someone Elsa does not know as a task user has worked on no task; their own raised instances still count.
        if (await identities.ResolveAsync(user, ct) is not { } actor) return ([], []);
        var query = new UserTaskQuery { TenantId = actor.Subject.TenantId };
        // A task I asked to complete that did complete (a refused completion leaves the task open for someone else).
        var workedOn = await elsaQuery.InstanceIdsAsync(query with { Statuses = [UserTaskStatus.Completed, UserTaskStatus.Completing] },
            new TaskFilter(CompletedBy: actor.Subject), ct);
        // A role that cannot claim has no available count, so what it could not claim is not waiting for it.
        TaskListScope[] views = actor.HasPermission("user-tasks", "claim") ? [TaskListScope.Pending, TaskListScope.Available] : [TaskListScope.Pending];
        var waiting = new HashSet<string>();
        foreach (var view in views)
            if (await ViewAsync(actor, view, ct) is var (scope, statuses))
                waiting.UnionWith(await elsaQuery.InstanceIdsAsync(query with { Scope = scope, Statuses = statuses }, new TaskFilter(), ct));
        return (workedOn, [.. waiting]);
    }

    /// <summary>
    /// The user's own tasks of scope Available or Pending (and the dashboard count of the same name): Elsa's scope and the default
    /// statuses. Null when the user may not see them (no user-tasks:view).
    /// </summary>
    private async Task<(UserTaskQueryScope Scope, UserTaskStatus[] Statuses)?> ViewAsync(UserTaskActor actor, TaskListScope view, CancellationToken ct)
    {
        var (kind, statuses) = view switch
        {
            TaskListScope.Available => (UserTaskQueryScopeKind.Available, Open),
            TaskListScope.Pending => (UserTaskQueryScopeKind.Assigned, Held),
            _ => throw new ArgumentOutOfRangeException(nameof(view), view, "Only Available and Pending are about tasks."),
        };
        return await access.CreateScopeAsync(actor, kind, ct) is { } scope ? (scope, statuses) : null;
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
