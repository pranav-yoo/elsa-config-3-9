using System.Security.Claims;
using Elsa.Authorization;

namespace IlWorkflow.Infrastructure.Authorization;

/// <summary>Reads Elsa permissions from the signed-in user's "permissions" claims (wildcards such as "workflows/*" are honoured).</summary>
public static class PermissionChecks
{
    /// <summary>True when one of the user's permissions grants <paramref name="verb"/> on <paramref name="resource"/>.</summary>
    public static bool HasPermission(ClaimsPrincipal user, string resource, string verb) =>
        user.FindAll("permissions").Any(claim => Permission.TryParse(claim.Value, out var grant) && PermissionMatcher.Satisfies(grant, new Permission(resource, verb)));
    /// <summary>A configurator (the administrator role): creates, edits and publishes configurations and sees every ticket.</summary>
    public static bool IsConfigurator(ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true && HasPermission(user, "workflows/definitions", "write");
}
