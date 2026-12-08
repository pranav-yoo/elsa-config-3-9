using IlWorkflow.Contracts.Users;
using IlWorkflow.Infrastructure.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IlWorkflow.API.Controllers;

/// <summary>Elsa Identity users: for group membership and pickers. The rules live in <see cref="UserService"/>; never returns credentials.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/users")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize]
public sealed class UsersController(UserService users) : ControllerBase
{
    /// <summary>Create a user (no id), or edit or delete one (with id). Configurators only.</summary>
    [HttpPost]
    [Authorize(Policy = "WorkflowConfigurator")]
    [ProducesResponseType(typeof(Result<UserSummary>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Save([FromBody] SaveUserRequest request, CancellationToken ct) =>
        await users.SaveAsync(User, request, ct) is { } saved ? ApiResultHelper.Ok(saved) : ApiResultHelper.Ok<object?>(null, "User deleted.");

    /// <param name="id">Optional: one user.</param>
    /// <param name="role">Optional: only users with this role, a role id from GET /api/v1/roles.</param>
    /// <param name="search">Optional: only users whose name contains this text (any case).</param>
    /// <param name="includeGroups">Optional: also return each user's groups (one extra query for the whole list).</param>
    [HttpGet]
    [ProducesResponseType(typeof(Result<UserSummary[]>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] string? id, [FromQuery] string? role, [FromQuery] string? search, [FromQuery(Name = "include_groups")] bool includeGroups = false,
        CancellationToken ct = default) =>
        ApiResultHelper.Ok(await users.GetAsync(User, id, role, search, includeGroups, ct));
}
