using System.Security.Claims;
using Elsa.Authorization;
using ILWorkFlow.Infrastructure.Groups;

namespace ILWorkFlow.Infrastructure.Authorization;

/// <summary>
/// The signed-in user as our rules need them, read once from the token's claims: id, organization, member groups and
/// Elsa permissions. Every rule reads the claims through this (the groups claim name lives in GroupClaims.Type).
/// </summary>
/// <param name="Id">The Elsa user id ("sub" / name identifier); null when the token has none.</param>
/// <param name="Tenant">The organization; "" is the default one. Always "" today: WorkflowRequestGuard refuses tokens with a tenant.</param>
/// <param name="Groups">Ids of the member groups the user is in (the "groups" claims GroupClaims adds per request).</param>
/// <param name="Permissions">Elsa permissions of the user's role, for example "user-tasks:view" or "*".</param>
public sealed record Caller(string? Id, string Tenant, IReadOnlySet<string> Groups, IReadOnlyList<string> Permissions, bool IsAuthenticated)
{
    public static Caller From(ClaimsPrincipal user) => new(
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"),
        user.FindFirstValue("tenant") ?? "",
        user.FindAll(GroupClaims.Type).Select(claim => claim.Value).ToHashSet(),
        user.FindAll("permissions").Select(claim => claim.Value).ToArray(),
        user.Identity?.IsAuthenticated == true);

    /// <summary>True when one of the permissions grants <paramref name="verb"/> on <paramref name="resource"/> (wildcards such as "workflows/*:*" or "*" count).</summary>
    public bool Can(string resource, string verb) =>
        Permissions.Any(value => Permission.TryParse(value, out var grant) && PermissionMatcher.Satisfies(grant, new Permission(resource, verb)));

    /// <summary>A configurator (the administrator role): creates, edits and publishes configurations and sees every ticket.</summary>
    public bool IsConfigurator => IsAuthenticated && Can("workflows/definitions", "write");
}
