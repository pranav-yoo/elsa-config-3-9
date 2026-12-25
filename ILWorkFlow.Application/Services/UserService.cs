using System.Security.Claims;
using Elsa.Identity.Entities;
using FluentValidation;
using ILWorkFlow.Contracts.Users;

namespace ILWorkFlow.Application.Services;

/// <summary>
/// Create, edit, delete and read users (POST /api/v1/users and /users/get). Elsa stores the login (its user name is the email);
/// il_workflow.users stores the employee details. Configurators manage users (UsersController's policy on POST);
/// configurators and anyone who may assign tasks (user-tasks:assign) may list them.
/// </summary>
public sealed class UserService(IUserInfra users, IRoleInfra roles)
{
    /// <summary>Creates (no id) or updates (with id) a user. Returns the saved user, or null when it was deleted.</summary>
    public async Task<UserSummary?> SaveAsync(ClaimsPrincipal caller, SaveUserRequest request, CancellationToken ct)
    {
        var me = Caller.From(caller);
        await new SaveUserRequestValidator(users, roles, me).ValidateAndThrowAsync(request, ct);

        if (request.Deleted)
        {
            // The Elsa user and the group memberships go; our row stays, marked deleted, so history keeps the name.
            await users.DeleteAsync(request.Id!, me.Id, ct);
            return null;
        }

        var now = DateTimeOffset.UtcNow;
        var user = request.Id is { Length: > 0 }
            ? (await users.FindAsync(request.Id, ct))!
            : new User { Id = users.NewId(), TenantId = me.Tenant };
        var details = (await users.DetailsAsync([user.Id], ct)).GetValueOrDefault(user.Id)
            ?? new UserRecord { UserId = user.Id, TenantId = me.Tenant, EmpId = request.EmpId!.Trim(), CreatedAt = now };
        if (!string.IsNullOrWhiteSpace(request.Email)) details.Email = SaveUserRequestValidator.NormalizeEmail(request.Email);
        if (request.MobileNo is not null) details.MobileNo = request.MobileNo.Trim() is { Length: > 0 } mobile ? mobile : null; // "" clears it
        if (!string.IsNullOrWhiteSpace(request.Role)) user.Roles = [request.Role]; // Elsa stores a list; ours always has one
        details.Name = request.Name!.Trim();
        details.RoleId = user.Roles.FirstOrDefault();
        (details.UpdatedAt, details.UpdatedBy) = (now, me.Id);
        user.Name = details.Email; // the login
        await users.SaveAsync(user, request.Password, details, ct);

        // A new user can be put in groups in the same call (the groups were checked above). This is a second save: if it
        // fails, the user exists in no group and can be added later.
        var summary = ToSummary(user, details, user.Roles.FirstOrDefault() is { } roleId ? (await roles.FindAsync(roleId, ct))?.Name : null);
        if (request.Groups is null) return summary;
        await users.AddToGroupsAsync(user.Id, request.Groups, ct);
        return summary with { Groups = (await users.GroupsOfAsync([user.Id], ct)).GetValueOrDefault(user.Id, []) };
    }

    /// <summary>One user (with <paramref name="id"/>) or all users, optionally only those with <paramref name="role"/>
    /// and whose name, email or employee id contains <paramref name="search"/> (any case). <paramref name="includeGroups"/>
    /// adds each user's groups (one extra query for the whole page; none when false). Never returns passwords.</summary>
    public async Task<Page<UserSummary>> GetAsync(ClaimsPrincipal caller, string? id, string? role, string? search, bool includeGroups, int pageNo, int pageSize,
        CancellationToken ct)
    {
        Paging.Check(pageNo, pageSize);
        var me = Caller.From(caller);
        if (!me.IsConfigurator && !me.Can("user-tasks", "assign"))
            throw new DomainException(ErrorCode.Forbidden, "Only configurators and users who may assign tasks can list users.");

        // shortcut: loads every user and filters in memory; page it in the store if the directory grows past a few thousand.
        var all = id is null ? (await users.ListAsync(ct)).ToArray() : new[] { await users.FindAsync(id, ct) }.OfType<User>().ToArray();
        if (id is not null && all.Length == 0) throw new DomainException(ErrorCode.NotFound, $"User '{id}' does not exist.");
        var details = await users.DetailsAsync(all.Select(user => user.Id).ToArray(), ct);
        var roleNames = (await roles.ListAsync(ct)).ToDictionary(r => r.Id, r => r.Name); // one query for the whole list
        var text = search?.Trim();
        var found = all.Where(user => string.IsNullOrEmpty(role) || user.Roles.Contains(role))
            .Select(user => ToSummary(user, details.GetValueOrDefault(user.Id), user.Roles.FirstOrDefault() is { } roleId ? roleNames.GetValueOrDefault(roleId) : null))
            .Where(user => string.IsNullOrEmpty(text) || new[] { user.Name, user.Email, user.EmpId, user.MobileNo }
                .Any(value => value?.Contains(text, StringComparison.OrdinalIgnoreCase) == true))
            .OrderBy(user => user.Name)
            .ToArray();
        var page = Paging.Of(found, pageNo, pageSize);
        if (!includeGroups || page.Items.Count == 0) return page;

        var groupsOfUsers = await users.GroupsOfAsync(page.Items.Select(user => user.Id).ToArray(), ct); // only this page's users
        return page with { Items = page.Items.Select(user => user with { Groups = groupsOfUsers.GetValueOrDefault(user.Id, []) }).ToList() };
    }

    /// <summary>A user saved before employee details existed shows the Elsa user name and no employee id or email.</summary>
    private static UserSummary ToSummary(User user, UserRecord? details, string? roleName) =>
        new(user.Id, details?.EmpId, details?.Name ?? user.Name, details?.Email, user.Roles.FirstOrDefault(), roleName, MobileNo: details?.MobileNo);
}
