using System.Security.Claims;
using Elsa.Identity.Contracts;
using Elsa.Identity.Entities;
using Elsa.Identity.Models;
using Elsa.Workflows;
using FluentValidation;
using IlWorkflow.Contracts.Users;
using IlWorkflow.Infrastructure.Groups;

namespace IlWorkflow.Infrastructure.Users;

/// <summary>
/// Create, edit, delete and read Elsa users (POST and GET /api/v1/users). Elsa stores them; this class only adds our rules.
/// Configurators manage users (UsersController's policy on POST); configurators and anyone who may assign tasks (user-tasks:assign) may list them.
/// </summary>
public sealed class UserService(IUserStore users, IRoleStore roles, ISecretHasher hasher, IIdentityGenerator ids, MemberGroups groups)
{
    /// <summary>Creates (no id) or updates (with id) a user. Returns the saved user, or null when it was deleted.</summary>
    public async Task<UserSummary?> SaveAsync(ClaimsPrincipal caller, SaveUserRequest request, CancellationToken ct)
    {
        var callerId = caller.FindFirstValue(ClaimTypes.NameIdentifier) ?? caller.FindFirstValue("sub");
        await new SaveUserRequestValidator(users, roles, groups, callerId).ValidateAndThrowAsync(request, ct);

        if (request.Deleted)
        {
            // Elsa users have no "deleted" flag, so the user is removed, together with their group memberships.
            await users.DeleteAsync(new UserFilter { Id = request.Id }, ct);
            await groups.RemoveUserAsync(request.Id!, ct);
            return null;
        }

        var user = request.Id is { Length: > 0 }
            ? (await users.FindAsync(new UserFilter { Id = request.Id }, ct))!
            : new User { Id = ids.GenerateId(), TenantId = caller.FindFirstValue("tenant") ?? "" };
        user.Name = request.Name!.Trim();
        if (!string.IsNullOrWhiteSpace(request.Role)) user.Roles = [request.Role]; // Elsa stores a list; ours always has one
        if (!string.IsNullOrEmpty(request.Password))
        {
            var hashed = hasher.HashSecret(request.Password);
            (user.HashedPassword, user.HashedPasswordSalt) = (hashed.EncodeSecret(), hashed.EncodeSalt());
        }

        await users.SaveAsync(user, ct);

        // A new user can be put in groups in the same call (the groups were checked above). Elsa stores the user and we
        // store memberships, so this is a second save: if it fails, the user exists in no group and can be added later.
        if (request.Groups is null) return ToSummary(user);
        await groups.AddUserAsync(user.Id, request.Groups, ct);
        return ToSummary(user) with { Groups = (await groups.GroupsOfAsync([user.Id], ct)).GetValueOrDefault(user.Id, []) };
    }

    /// <summary>One user (with <paramref name="id"/>) or all users, optionally only those with <paramref name="role"/>
    /// and whose name contains <paramref name="search"/> (any case). <paramref name="includeGroups"/> adds each user's groups
    /// (one extra query for the whole page; none when false). Never returns passwords.</summary>
    public async Task<UserSummary[]> GetAsync(ClaimsPrincipal caller, string? id, string? role, string? search, bool includeGroups, CancellationToken ct)
    {
        if (!PermissionChecks.IsConfigurator(caller) && !PermissionChecks.HasPermission(caller, "user-tasks", "assign"))
            throw new ApiException(403, "Only configurators and users who may assign tasks can list users.");

        // shortcut: loads every user and filters in memory; page it in the store if the directory grows past a few thousand.
        var all = id is null ? await users.FindManyAsync(new UserFilter(), ct) : [.. new[] { await users.FindAsync(new UserFilter { Id = id }, ct) }.OfType<User>()];
        if (id is not null && !all.Any()) throw new ApiException(404, $"User '{id}' does not exist.");
        var found = all.Where(user => string.IsNullOrEmpty(role) || user.Roles.Contains(role))
            .Where(user => string.IsNullOrWhiteSpace(search) || user.Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(user => user.Name)
            .Select(ToSummary)
            .ToArray();
        if (!includeGroups || found.Length == 0) return found;

        var groupsOfUsers = await groups.GroupsOfAsync(found.Select(user => user.Id).ToArray(), ct);
        return found.Select(user => user with { Groups = groupsOfUsers.GetValueOrDefault(user.Id, []) }).ToArray();
    }

    private static UserSummary ToSummary(User user) => new(user.Id, user.Name, user.Roles.FirstOrDefault());
}
