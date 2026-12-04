using Elsa.Authorization;
using Elsa.Identity.Contracts;
using Elsa.Identity.Models;

namespace IlWorkflow.Infrastructure.Identity;

/// <summary>Reads what a user may do from their Elsa role's permissions (wildcards such as "*" count), never from role names.</summary>
public sealed class TaskPermissions(IUserProvider users, IRoleStore roles) : ITaskPermissions
{
    private static readonly Permission Complete = new("user-tasks", "complete");

    public async Task<bool> CanCompleteTasksAsync(string userId, CancellationToken ct)
    {
        var user = await users.FindAsync(new UserFilter { Id = userId }, ct);
        if (user is null || user.Roles.Count == 0) return false;
        var userRoles = await roles.FindManyAsync(new RoleFilter { Ids = user.Roles.ToList() }, ct);
        return userRoles.SelectMany(role => role.Permissions)
            .Any(p => Permission.TryParse(p, out var grant) && PermissionMatcher.Satisfies(grant, Complete));
    }
}
