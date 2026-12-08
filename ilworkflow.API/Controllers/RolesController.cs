using IlWorkflow.Contracts.Roles;
using IlWorkflow.Infrastructure.Roles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IlWorkflow.API.Controllers;

/// <summary>Elsa Identity roles: a name and its permissions; users get roles. The rules live in <see cref="RoleService"/>.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/roles")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize(Policy = "WorkflowConfigurator")] // configurators only: denied callers get a plain 403
public sealed class RolesController(RoleService roles) : ControllerBase
{
    /// <summary>Create a role (no id) or edit one (with id). Configurators only.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(Result<RoleResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Save([FromBody] SaveRoleRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await roles.SaveAsync(User, request, ct));

    /// <param name="id">Optional: one role. Without it, every role.</param>
    [HttpGet]
    [ProducesResponseType(typeof(Result<RoleResponse[]>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromQuery] string? id, CancellationToken ct) => ApiResultHelper.Ok(await roles.GetAsync(id, ct));
}
