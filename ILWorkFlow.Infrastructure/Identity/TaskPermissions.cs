using Elsa.Authorization;
using Elsa.Identity.Contracts;
using Elsa.Identity.Entities;
using Elsa.Identity.Models;
using Elsa.Persistence.EFCore;
using Elsa.Persistence.EFCore.Modules.Identity;

namespace ILWorkFlow.Infrastructure.Identity;

/// <summary>Reads what a user may do from their Elsa role's permissions (wildcards such as "*" count), never from role names.</summary>
public sealed class TaskPermissions(EntityStore<IdentityElsaDbContext, User> users, IRoleStore roles) : ITaskPermissions
{
    private static readonly Permission[] Review = [new("user-tasks", "claim"), new("user-tasks", "complete")];

    public async Task<bool> CanReviewTasksAsync(string userId, CancellationToken ct) => (await ReviewersAsync([userId], ct)).Count > 0;

    public async Task<IReadOnlyList<string>> ReviewersAsync(IReadOnlyCollection<string> userIds, CancellationToken ct)
    {
        // Elsa's own user filter takes one id, so this asks its store directly.
        var ids = userIds.ToList();
        var found = (await users.FindManyAsync(user => ids.Contains(user.Id), ct)).ToDictionary(user => user.Id, user => user.Roles);
        var roleIds = found.Values.SelectMany(x => x).Distinct().ToList();
        if (roleIds.Count == 0) return []; // an empty role filter would mean every role
        var reviewing = (await roles.FindManyAsync(new RoleFilter { Ids = roleIds }, ct)).ToDictionary(role => role.Id, role => role.Permissions);
        return ids.Where(id => found.TryGetValue(id, out var own) && CanReview(own.SelectMany(role => reviewing.GetValueOrDefault(role) ?? []))).ToList();
    }

    private static bool CanReview(IEnumerable<string> permissions)
    {
        var grants = permissions.ToList();
        return Review.All(needed => grants.Any(p => Permission.TryParse(p, out var grant) && PermissionMatcher.Satisfies(grant, needed)));
    }
}
