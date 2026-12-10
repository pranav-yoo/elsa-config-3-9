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
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize(Policy = "WorkflowConfigurator")] // configurators only: denied callers get a plain 403
public sealed class AttributeConfigurationsController(AttributeConfigurationService service) : ControllerBase
{
    /// <summary>Create attr_config_version_id of work_flow_definition_id, or replace its attributes while it is not frozen.
    /// attribute_key must be unique across all sections and sub-sections.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(Result<AttributeConfigurationVersionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
    [RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> Save([FromBody] SaveAttributeConfigurationRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await service.SaveAsync(User, request, ct));

    /// <summary>The versions of work_flow_definition_id's attribute configuration, oldest first, each with its status
    /// (no attributes). attr_config_version_id is optional: with it, only that version. Nothing found: an empty list.</summary>
    [HttpPost("get-version")]
    [ProducesResponseType(typeof(Result<AttributeConfigurationVersionDto[]>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetVersions([FromBody] GetAttributeConfigurationRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await service.GetVersionsAsync(request, ct));
}
