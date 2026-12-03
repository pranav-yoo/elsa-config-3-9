using System.Security.Claims;
using Elsa.Authorization;

namespace IlWorkflow.Infrastructure.Authorization;

/// <summary>Reads Elsa permissions from the signed-in user's "permissions" claims (wildcards such as "workflows/*" are honoured).</summary>
public static class PermissionChecks
{
    /// <summary>True when one of the user's permissions grants <paramref name="verb"/> on <paramref name="resource"/>.</summary>
    public static bool HasPermission(ClaimsPrincipal user, string resource, string verb) =>
        user.FindAll("permissions").Any(claim => Permission.TryParse(claim.Value, out var grant) && PermissionMatcher.Satisfies(grant, new Permission(resource, verb)));
    /// <summary>May create, edit and publish workflow configurations.</summary>
    public static bool IsConfigurator(ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true && HasPermission(user, "workflows/definitions", "write");
    /// <summary>True when a permission (wildcards such as "*" or "user-tasks:*" count) grants user-tasks:supervise.</summary>
    public static bool GrantsSupervision(string permission) =>
        Permission.TryParse(permission, out var grant) && PermissionMatcher.Satisfies(grant, new Permission("user-tasks", "supervise"));

    /// <summary>A role that makes its users overall supervisors: the admin roles, or one with a supervising permission.</summary>
    public static bool IsSupervisorRole(string roleId, IEnumerable<string> permissions) =>
        roleId is "admin" or "Administrator" || permissions.Any(GrantsSupervision);

    /// <summary>Administrators and users with user-tasks:supervise: may see and manage every ticket.</summary>
    public static bool IsSupervisor(ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true &&
        (user.IsInRole("admin") || user.IsInRole("Administrator") || HasPermission(user, "user-tasks", "supervise"));
}
