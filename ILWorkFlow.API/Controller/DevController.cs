using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ILWorkFlow.API.Controller;

/// <summary>Development-only helpers for the samples and live tests; every action answers 404 outside Development.
/// Not copied to the office (see MIGRATION.md).</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/dev")]
[Produces("application/json")]
[Authorize(Policy = "WorkflowConfigurator")]
public sealed class DevController(IDevAttributeConfigurationSeed seed, IWebHostEnvironment environment) : ControllerBase
{
    /// <summary>Insert or replace one attribute configuration version (status defaults to ACTIVE), as the office API would.</summary>
    [HttpPost("attribute-configurations")]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveAttributeConfiguration([FromBody] SaveAttributeConfigurationRequest request, CancellationToken ct)
    {
        if (!environment.IsDevelopment()) return NotFound();
        await seed.SaveAsync(request, Caller.From(User).Id ?? "dev", ct);
        return ApiResultHelper.Ok<object?>(null, "Attribute configuration saved.");
    }
}
