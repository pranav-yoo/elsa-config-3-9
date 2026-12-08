using System.Security.Claims;

namespace IlWorkflow.Infrastructure.Authorization;

/// <summary>Permission checks on a ClaimsPrincipal, for code that has no <see cref="Caller"/> yet (the authorization policy).</summary>
public static class PermissionChecks
{
    /// <summary>True when one of the user's permissions grants <paramref name="verb"/> on <paramref name="resource"/>.</summary>
    public static bool HasPermission(ClaimsPrincipal user, string resource, string verb) => Caller.From(user).Can(resource, verb);
    /// <summary>A configurator (the administrator role), see <see cref="Caller.IsConfigurator"/>.</summary>
    public static bool IsConfigurator(ClaimsPrincipal user) => Caller.From(user).IsConfigurator;
}
