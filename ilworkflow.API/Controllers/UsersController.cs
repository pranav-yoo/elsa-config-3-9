using IlWorkflow.Contracts.Users;
using IlWorkflow.Infrastructure.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IlWorkflow.API.Controllers;

/// <summary>Elsa Identity users: for group membership and pickers. The rules live in <see cref="UserService"/>; never returns credentials.</summary>
[ApiController]
[Route("api/users")]
[Authorize]
public sealed class UsersController(UserService users) : ControllerBase
{
    /// <summary>Create a user (no id), or edit or delete one (with id). Configurators only.</summary>
    [HttpPost]
    public async Task<IActionResult> Save([FromBody] SaveUserRequest request, CancellationToken ct) =>
        await users.SaveAsync(User, request, ct) is { } saved ? ApiResultHelper.Ok(saved) : ApiResultHelper.Ok<object?>(null, "User deleted.");

    /// <param name="id">Optional: one user.</param>
    /// <param name="role">Optional: only users with this role, for example "Approver".</param>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? id, [FromQuery] string? role, CancellationToken ct) =>
        ApiResultHelper.Ok(await users.GetAsync(User, id, role, ct));
}
