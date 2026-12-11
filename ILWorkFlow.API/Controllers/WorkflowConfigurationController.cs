using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ILWorkFlow.API.Controllers;

/// <summary>Configuration is application-owned; execution, tasks and history use Elsa's native APIs.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/workflow-configurations")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize(Policy = "WorkflowConfigurator")]
public sealed class WorkflowConfigurationController(IWorkflowConfigurationService service) : ControllerBase
{
    /// <summary>
    /// The only write endpoint. Without workflow_definition_id it creates a new definition. With only workflow_definition_id
    /// it creates that definition (409 if it exists). With both IDs it updates that draft version.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(Result<WorkflowConfigurationResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Save([FromBody] SaveConfigurationRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(ToResponse(await service.SaveAsync(request, ct)));

    /// <summary>Read one configuration version. workflow_version is optional: without it the latest version is returned.</summary>
    [HttpPost("get")]
    [ProducesResponseType(typeof(Result<WorkflowConfigurationResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromBody] GetConfigurationRequest request, CancellationToken ct)
    {
        await new GetConfigurationRequestValidator().ValidateAndThrowAsync(request, ct);
        return ApiResultHelper.Ok(ToResponse(await service.GetAsync(request.WorkflowDefinitionId!, request.WorkflowVersion, ct)));
    }

    /// <summary>The definition's versions, oldest first, each with its status (Draft, Published or Retired) and attribute
    /// configuration version, without the configuration. workflow_version is optional: with it, only that version.
    /// Nothing found: an empty list.</summary>
    [HttpPost("get-version")]
    [ProducesResponseType(typeof(Result<WorkflowVersionResponse[]>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetVersions([FromBody] GetConfigurationRequest request, CancellationToken ct)
    {
        await new GetConfigurationRequestValidator().ValidateAndThrowAsync(request, ct);
        return ApiResultHelper.Ok(await service.GetVersionsAsync(request.WorkflowDefinitionId!, request.WorkflowVersion, ct));
    }

    /// <summary>Run FluentValidation without changing or publishing the configuration.</summary>
    [HttpPost("{workflowDefinitionId}/versions/{workflowVersion:int}/validate")]
    [ProducesResponseType(typeof(Result<ValidateConfigurationResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Validate(string workflowDefinitionId, int workflowVersion, CancellationToken ct)
    {
        await service.ValidateAsync(workflowDefinitionId, workflowVersion, ct);
        return ApiResultHelper.Ok(new ValidateConfigurationResponse(true));
    }

    /// <summary>Publish through Elsa; the bound snapshot becomes immutable only when publication succeeds.</summary>
    [HttpPost("{workflowDefinitionId}/versions/{workflowVersion:int}/publish")]
    [ProducesResponseType(typeof(Result<WorkflowConfigurationResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Publish(string workflowDefinitionId, int workflowVersion, CancellationToken ct) =>
        ApiResultHelper.Ok(ToResponse(await service.PublishAsync(workflowDefinitionId, workflowVersion, ct)));

    /// <summary>Take the published version down so no new instance starts on it, and make it an editable draft again.
    /// 409 while any instance runs on it or a workflow instance (draft or open) is pinned to it.</summary>
    [HttpPost("{workflowDefinitionId}/versions/{workflowVersion:int}/unpublish")]
    [ProducesResponseType(typeof(Result<WorkflowConfigurationResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Unpublish(string workflowDefinitionId, int workflowVersion, CancellationToken ct) =>
        ApiResultHelper.Ok(ToResponse(await service.UnpublishAsync(workflowDefinitionId, workflowVersion, ct)));

    private static WorkflowConfigurationResponse ToResponse(WorkflowConfiguration row) => new(
        row.DefinitionId, row.DefinitionVersion, row.AttrConfigVersionId, row.Revision, row.Ready,
        ConfigurationJson.Read<WorkflowSetup>(row.ConfigurationJson));
}
