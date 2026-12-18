using System.Security.Claims;
using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using ILWorkFlow.Infrastructure.Groups;

namespace ILWorkFlow.Infrastructure.Authentication;

/// <summary>
/// Turns the caller's email (from the company token, read by the company package's IILAuthNUser) into the request's
/// claims: the Elsa user whose name is that email, its id, role, permissions and member groups. Roles and permissions
/// always come from that Elsa user; the token only says WHO the caller is. The company gateway checks the token itself,
/// so this API must only be reachable through that gateway. No ASP.NET authentication or authorization package is used.
/// </summary>
public sealed class ElsaUserPrincipal(IUserProvider users, IRoleProvider roles, MemberGroups groups)
{
    public const string Scheme = "CompanyToken";

    /// <summary>The claims of the Elsa user named <paramref name="email"/>; null when the email is empty or matches no user.</summary>
    public async Task<ClaimsPrincipal?> FindAsync(string? email, CancellationToken ct)
    {
        email = email?.Trim().ToLowerInvariant(); // emails are stored lowercase
        if (string.IsNullOrEmpty(email)) return null;
        var user = await users.FindAsync(new UserFilter { Name = email }, ct);
        if (user is null) return null;

        var userRoles = await roles.FindManyAsync(new RoleFilter { Ids = user.Roles }, ct);
        var claims = new List<Claim>
        {
            new("sub", user.Id), new(ClaimTypes.NameIdentifier, user.Id),
            new("name", user.Name), new(ClaimTypes.Name, user.Name)
        };
        foreach (var role in user.Roles) claims.Add(new(ClaimTypes.Role, role));
        foreach (var permission in userRoles.SelectMany(x => x.Permissions).Distinct(StringComparer.Ordinal)) claims.Add(new("permissions", permission));
        // Elsa User Tasks matches group tasks against these claims (UserTasksOptions.GroupClaimTypes); we read them too.
        var groupsOfUser = (await groups.GroupsOfAsync([user.Id], ct)).GetValueOrDefault(user.Id, []);
        claims.AddRange(groupsOfUser.Select(group => new Claim(GroupClaims.Type, group.Id)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme, ClaimTypes.Name, ClaimTypes.Role));
    }
}
