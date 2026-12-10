using IlWorkflow.Contracts.WorkflowInstances;
using IlWorkflow.Infrastructure.WorkflowInstances;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IlWorkflow.API.Controllers;

/// <summary>Workflow instances: our record of a request and its data. The rules live in <see cref="WorkflowInstanceService"/>;
/// this only binds HTTP.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/workflow-instances")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize]
public sealed class WorkflowInstancesController(WorkflowInstanceService instances) : ControllerBase
{
    /// <summary>save_type DRAFT keeps unsubmitted changes (no checks); SUBMIT commits them (mandatory attributes checked): the
    /// requester's first submit starts the workflow, a correction's submit sends it on, an approver's submit only saves.
    /// Without instance_number this creates the instance and its number.</summary>
    [HttpPost("save")]
    [ProducesResponseType(typeof(Result<WorkflowInstanceResponse>), StatusCodes.Status200OK)]
    [RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> Save([FromBody] SaveInstanceRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await instances.SaveAsync(User, request, ct));

    /// <summary>Press one of the current stage's buttons (the approver holding its task) on the submitted data.</summary>
    [HttpPost("{instanceNumber:long}/actions")]
    [ProducesResponseType(typeof(Result<WorkflowInstanceResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Act(long instanceNumber, [FromBody] InstanceActionRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await instances.ActAsync(User, instanceNumber, request, ct));

    /// <summary>Instances whose searchable attributes match every filter, newest first.</summary>
    [HttpPost("search")]
    [ProducesResponseType(typeof(Result<InstanceSearchPage>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromBody] InstanceSearchRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await instances.SearchAsync(User, request, ct));

    /// <summary>An instance with its submitted and draft data.</summary>
    [HttpPost("get")]
    [ProducesResponseType(typeof(Result<WorkflowInstanceResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromBody] GetInstanceRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await instances.GetAsync(User, request.InstanceNumber, ct));
}
