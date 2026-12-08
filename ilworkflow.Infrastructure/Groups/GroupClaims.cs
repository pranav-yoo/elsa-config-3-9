using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace IlWorkflow.Infrastructure.Groups;

/// <summary>
/// Adds one "groups" claim per group of the signed-in user, read fresh on every request.
/// Elsa User Tasks reads this claim type by default (UserTasksOptions.GroupClaimTypes) and uses it to decide who may
/// claim a task given to a group. We read it too, for observer and supervisor rights.
/// </summary>
public sealed class GroupClaims(MemberGroups groups) : IClaimsTransformation
{
    public const string Type = "groups";

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        // ASP.NET may call this more than once per request: add the claims only once.
        if (userId is null || principal.HasClaim(claim => claim.Type == Type)) return principal;

        var groupsOfUser = (await groups.GroupsOfAsync([userId], CancellationToken.None)).GetValueOrDefault(userId, []);
        principal.AddIdentity(new ClaimsIdentity(groupsOfUser.Select(group => new Claim(Type, group.Id))));
        return principal;
    }

    /// <summary>The group ids of a signed-in user (added by <see cref="TransformAsync"/>).</summary>
    public static HashSet<string> Of(ClaimsPrincipal user) => user.FindAll(Type).Select(claim => claim.Value).ToHashSet();
}
