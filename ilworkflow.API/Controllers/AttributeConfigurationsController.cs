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
    /// <summary>The versions of work_flow_definition_id's attribute configuration, oldest first, each with its status
    /// (no attributes). No versions yet: an empty list. attr_config_version_id is ignored here.</summary>
    [HttpPost("get")]
    [ProducesResponseType(typeof(Result<AttributeConfigurationVersionDto[]>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromBody] GetAttributeConfigurationRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await service.ListAsync(request, ct));

    /// <summary>One version (work_flow_definition_id and attr_config_version_id, both required) with its sections and attributes.</summary>
    [HttpPost("get-version")]
    [ProducesResponseType(typeof(Result<AttributeConfigurationDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetVersion([FromBody] GetAttributeConfigurationRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await service.GetVersionAsync(request, ct));
}
