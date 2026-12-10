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
    /// <summary>Save unsubmitted changes (no checks). Without instance_number this creates the instance (DRAFT) and its number.</summary>
    [HttpPost("draft")]
    [ProducesResponseType(typeof(Result<WorkflowInstanceResponse>), StatusCodes.Status200OK)]
    [RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> Draft([FromBody] SaveInstanceRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await instances.DraftAsync(User, request, ct));

    /// <summary>Commit the data (mandatory attributes checked). The requester's first submit starts the workflow and a
    /// correction's submit sends it on; an approver's submit only saves.</summary>
    [HttpPost("submit")]
    [ProducesResponseType(typeof(Result<WorkflowInstanceResponse>), StatusCodes.Status200OK)]
    [RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> Submit([FromBody] SaveInstanceRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await instances.SubmitAsync(User, request, ct));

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
    [HttpGet("{instanceNumber:long}")]
    [ProducesResponseType(typeof(Result<WorkflowInstanceResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(long instanceNumber, CancellationToken ct) => ApiResultHelper.Ok(await instances.GetAsync(User, instanceNumber, ct));
}
