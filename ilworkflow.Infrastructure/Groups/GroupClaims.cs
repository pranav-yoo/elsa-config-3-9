using System.Security.Claims;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Groups;

/// <summary>
/// Adds one "groups" claim per (non-deleted) group of the signed-in user, read fresh on every request.
/// Elsa User Tasks reads this claim type by default (UserTasksOptions.GroupClaimTypes) and uses it to decide who may
/// claim a task given to a group. We read it too, for observer and supervisor rights.
/// </summary>
public sealed class GroupClaims(ApplicationDbContext db) : IClaimsTransformation
{
    public const string Type = "groups";

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        // ASP.NET may call this more than once per request: add the claims only once.
        if (userId is null || principal.HasClaim(claim => claim.Type == Type)) return principal;

        var groupIds = await db.MemberGroupUsers
            .Where(member => member.UserId == userId && db.MemberGroups.Any(group => group.Id == member.GroupId && !group.IsDeleted))
            .Select(member => member.GroupId)
            .ToListAsync();
        principal.AddIdentity(new ClaimsIdentity(groupIds.Select(id => new Claim(Type, id))));
        return principal;
    }

    /// <summary>The group ids of a signed-in user (added by <see cref="TransformAsync"/>).</summary>
    public static HashSet<string> Of(ClaimsPrincipal user) => user.FindAll(Type).Select(claim => claim.Value).ToHashSet();
}
