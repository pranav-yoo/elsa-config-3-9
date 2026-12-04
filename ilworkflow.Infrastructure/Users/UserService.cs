using System.Security.Claims;
using Elsa.Identity.Contracts;
using Elsa.Identity.Entities;
using Elsa.Identity.Models;
using Elsa.Workflows;
using FluentValidation;
using IlWorkflow.Contracts.Users;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Users;

/// <summary>
/// Create, edit, delete and read Elsa users (POST and GET /api/v1/users). Elsa stores them; this class only adds our rules.
/// Configurators manage users; configurators and anyone who may assign tasks (user-tasks:assign) may list them.
/// </summary>
public sealed class UserService(IUserStore users, IRoleStore roles, ISecretHasher hasher, IIdentityGenerator ids, ApplicationDbContext db)
{
    /// <summary>Creates (no id) or updates (with id) a user. Returns the saved user, or null when it was deleted.</summary>
    public async Task<UserSummary?> SaveAsync(ClaimsPrincipal caller, SaveUserRequest request, CancellationToken ct)
    {
        if (!PermissionChecks.IsConfigurator(caller)) throw new ApiException(403, "Only configurators can manage users.");
        var callerId = caller.FindFirstValue(ClaimTypes.NameIdentifier) ?? caller.FindFirstValue("sub");
        var tenant = caller.FindFirstValue("tenant") ?? "";
        await new SaveUserRequestValidator(users, roles, db, callerId, tenant).ValidateAndThrowAsync(request, ct);

        if (request.Deleted)
        {
            // Elsa users have no "deleted" flag, so the user is removed, together with their group memberships.
            await users.DeleteAsync(new UserFilter { Id = request.Id }, ct);
            await db.MemberGroupUsers.Where(member => member.UserId == request.Id).ExecuteDeleteAsync(ct);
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
        foreach (var groupId in (request.Groups ?? []).Distinct())
            db.MemberGroupUsers.Add(new MemberGroupUser { GroupId = groupId, UserId = user.Id });
        await db.SaveChangesAsync(ct);
        if (request.Groups is null) return ToSummary(user);
        var groups = await GroupsOfAsync([user.Id], ct);
        return ToSummary(user) with { Groups = groups.GetValueOrDefault(user.Id, []) };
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

        var groups = await GroupsOfAsync(found.Select(user => user.Id).ToArray(), ct);
        return found.Select(user => user with { Groups = groups.GetValueOrDefault(user.Id, []) }).ToArray();
    }

    // The non-deleted groups of these users, in ONE query (the UserId index on MemberGroupUsers), never one per user.
    private async Task<Dictionary<string, UserGroup[]>> GroupsOfAsync(string[] userIds, CancellationToken ct)
    {
        var rows = await db.MemberGroupUsers.AsNoTracking()
            .Where(member => userIds.Contains(member.UserId))
            .Join(db.MemberGroups.Where(group => !group.IsDeleted), member => member.GroupId, group => group.Id,
                (member, group) => new { member.UserId, group.Id, group.Name })
            .ToListAsync(ct);
        return rows.GroupBy(row => row.UserId)
            .ToDictionary(user => user.Key, user => user.OrderBy(row => row.Name).Select(row => new UserGroup(row.Id, row.Name)).ToArray());
    }

    private static UserSummary ToSummary(User user) => new(user.Id, user.Name, user.Roles.FirstOrDefault());
}
