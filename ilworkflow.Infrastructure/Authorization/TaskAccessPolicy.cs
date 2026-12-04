using IlWorkflow.Infrastructure.Workflows;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.UserTasks.Services;

namespace IlWorkflow.Infrastructure.Authorization;

/// <summary>
/// Elsa's own task access rules, plus two grants read from the task's tags (see TaskSnapshot.Tags):
/// <list type="bullet">
/// <item>"observe:&lt;group&gt;": members of that group may read the task.</item>
/// <item>"supervise:&lt;group&gt;": members may read, assign, release and cancel it (never complete it).</item>
/// </list>
/// Elsa asks this for every single-task read and command. Lists keep Elsa's own scope, so this never shows a user
/// more tasks in a list than Elsa would.
/// </summary>
public sealed class TaskAccessPolicy(DefaultUserTaskAccessPolicy elsa) : IUserTaskAccessPolicy
{
    private static readonly UserTaskAccessOperation[] ObserverOperations =
        [UserTaskAccessOperation.ReadSummary, UserTaskAccessOperation.ReadProtected];

    private static readonly UserTaskAccessOperation[] SupervisorOperations =
        [.. ObserverOperations, UserTaskAccessOperation.Assign, UserTaskAccessOperation.Release, UserTaskAccessOperation.Cancel];

    public Task<UserTaskQueryScope?> CreateScopeAsync(UserTaskActor actor, UserTaskQueryScopeKind kind, CancellationToken cancellationToken) =>
        elsa.CreateScopeAsync(actor, kind, cancellationToken);

    public async Task<bool> AuthorizeAsync(UserTask task, UserTaskActor actor, UserTaskAccessOperation operation, CancellationToken cancellationToken)
    {
        if (await elsa.AuthorizeAsync(task, actor, operation, cancellationToken)) return true;

        // Our grants: never for guests or another organization's tasks.
        if (actor.IsGuest || (task.TenantId ?? "") != (actor.Subject.TenantId ?? "")) return false;
        return (SupervisorOperations.Contains(operation) && InTaggedGroup(task, actor, TaskSnapshotTags.Supervise))
            || (ObserverOperations.Contains(operation) && InTaggedGroup(task, actor, TaskSnapshotTags.Observe));
    }

    // True when the task has a tag "<prefix><group>" for one of the user's groups.
    private static bool InTaggedGroup(UserTask task, UserTaskActor actor, string prefix) =>
        actor.Groups.Any(group => task.Tags.Contains(prefix + group.Id));
}
