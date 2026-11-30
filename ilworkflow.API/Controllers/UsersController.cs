using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IlWorkflow.API.Controllers;

/// <summary>
/// Users for pickers (stage members, supervisors, reassignment), read from Elsa Identity.
/// Configurators and supervisors only; returns IDs, names and roles, never credentials.
/// </summary>
[ApiController]
[Route("api/users")]
[Authorize]
public sealed class UsersController(IUserStore users) : ControllerBase
{
    /// <param name="role">Optional: only users with this role, for example "Approver".</param>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? role, CancellationToken ct)
    {
        if (!PermissionChecks.IsConfigurator(User) && !PermissionChecks.IsSupervisor(User))
            throw new ApiException(403, "Only configurators and supervisors can list users.");

        // shortcut: loads every user and filters in memory; page it in the store if the directory grows past a few thousand.
        var all = await users.FindManyAsync(new UserFilter(), ct);
        var items = all.Where(user => string.IsNullOrEmpty(role) || user.Roles.Contains(role))
            .OrderBy(user => user.Name)
            .Select(user => new UserSummary(user.Id, user.Name, [.. user.Roles]))
            .ToList();
        return ApiResultHelper.Ok(items);
    }
}
