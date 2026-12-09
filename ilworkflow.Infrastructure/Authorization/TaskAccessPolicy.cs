using IlWorkflow.Infrastructure.Workflows;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.UserTasks.Services;

namespace IlWorkflow.Infrastructure.Authorization;

/// <summary>
/// Elsa's own task access rules, plus one grant for the workflow's monitors (the task's "monitor:&lt;group&gt;" tags, see
/// TaskSnapshot.Tags): a member of a monitor group may do what their role's Elsa permissions allow on that task
/// (view = read it; assign = assign and release it; cancel; update), never complete it.
/// Elsa asks this for every single-task read and command. Lists keep Elsa's own scope.
/// </summary>
public sealed class TaskAccessPolicy(DefaultUserTaskAccessPolicy elsa) : IUserTaskAccessPolicy
{
    // What a monitor may do, and the user-tasks permission their role must grant for it.
    private static readonly Dictionary<UserTaskAccessOperation, string> MonitorOperations = new()
    {
        [UserTaskAccessOperation.ReadSummary] = "view",
        [UserTaskAccessOperation.ReadProtected] = "view",
        [UserTaskAccessOperation.Assign] = "assign",
        [UserTaskAccessOperation.Release] = "assign",
        [UserTaskAccessOperation.Cancel] = "cancel",
        [UserTaskAccessOperation.UpdateScheduling] = "update",
    };

    public Task<UserTaskQueryScope?> CreateScopeAsync(UserTaskActor actor, UserTaskQueryScopeKind kind, CancellationToken cancellationToken) =>
        elsa.CreateScopeAsync(actor, kind, cancellationToken);

    public async Task<bool> AuthorizeAsync(UserTask task, UserTaskActor actor, UserTaskAccessOperation operation, CancellationToken cancellationToken)
    {
        if (await elsa.AuthorizeAsync(task, actor, operation, cancellationToken)) return true;

        // Our grant: never for guests or another organization's tasks.
        if (actor.IsGuest || (task.TenantId ?? "") != (actor.Subject.TenantId ?? "")) return false;
        return MonitorOperations.TryGetValue(operation, out var verb)
            && actor.HasPermission("user-tasks", verb)
            && actor.Groups.Any(group => task.Tags.Contains(TaskSnapshotTags.Monitor + group.Id));
    }
}
