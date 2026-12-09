using IlWorkflow.Contracts.AttributeConfigurations;
using IlWorkflow.Infrastructure.AttributeConfigurations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IlWorkflow.API.Controllers;

/// <summary>Versioned ticket attribute configurations of a workflow definition. The rules live in <see cref="AttributeConfigurationService"/>.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/attribute-configurations")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize(Policy = "WorkflowConfigurator")] // configurators only: denied callers get a plain 403
public sealed class AttributeConfigurationsController(AttributeConfigurationService service) : ControllerBase
{
    /// <summary>Every attribute configuration version of work_flow_definition_id, oldest first, each with its attributes.
    /// attr_config_version_id is optional: with it, only that version (404 if missing). No versions yet: an empty list.</summary>
    [HttpPost("get")]
    [ProducesResponseType(typeof(Result<AttributeConfigurationDto[]>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromBody] GetAttributeConfigurationRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await service.GetAsync(request, ct));
}
