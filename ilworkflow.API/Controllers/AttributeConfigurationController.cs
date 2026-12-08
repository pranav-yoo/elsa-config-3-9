using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IlWorkflow.API.Controllers;

/// <summary>Attribute versions of a workflow definition. The rules live in <see cref="IAttributeConfigurationService"/>.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/attribute-configurations")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize(Policy = "WorkflowConfigurator")]
public sealed class AttributeConfigurationController(IAttributeConfigurationService service) : ControllerBase
{
    /// <summary>Insert the next attribute version of a workflow definition (1 for the first). Versions are never edited.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(Result<AttributeVersionResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] CreateAttributeVersionRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(ToResponse(await service.CreateVersionAsync(request, ct)));

    private static AttributeVersionResponse ToResponse(AttributeConfiguration row) => new(
        row.AttributeVersionId, row.WorkflowDefinitionId, row.AttributeVersion, row.CreatedAt,
        ConfigurationJson.Read<System.Text.Json.JsonElement>(row.ConfigurationJson));
}
