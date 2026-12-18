using ILWorkFlow.Contracts.DashboardLayouts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ILWorkFlow.API.Controller;

/// <summary>Dashboard layouts: the order of a workflow's dashboard attributes beside each task, one per attribute
/// configuration version. The rules live in <see cref="DashboardLayoutService"/>.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/dashboard-layouts")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize]
public sealed class DashboardLayoutController(DashboardLayoutService layouts) : ControllerBase
{
    /// <summary>Save a new order of the version's dashboard attributes. Configurators only; only once the attribute
    /// configuration is ACTIVE.</summary>
    [HttpPost("save")]
    [Authorize(Policy = "WorkflowConfigurator")]
    [ProducesResponseType(typeof(Result<IReadOnlyList<DashboardColumn>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Save([FromBody] SaveDashboardLayoutRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await layouts.SaveAsync(User, request, ct));

    /// <summary>The saved order, or the dashboard attributes in configuration order when none is saved.</summary>
    [HttpPost("get")]
    [ProducesResponseType(typeof(Result<IReadOnlyList<DashboardColumn>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromBody] GetDashboardLayoutRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await layouts.GetAsync(request, ct));
}
