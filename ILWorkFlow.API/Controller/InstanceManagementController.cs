using Elsa.UserTasks.Models;
using ILWorkFlow.Contracts.WorkflowInstances;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ILWorkFlow.API.Controller;

/// <summary>
/// Instance management: an approver's tasks (over <see cref="TaskService"/>: Elsa's task manager with the <c>Result&lt;T&gt;</c>
/// envelope and snake_case) and the stage actions on a workflow instance (<see cref="WorkflowInstanceService"/>).
/// Elsa applies the task access rules (candidates, owner, revisions, form validation). Command outcomes: see <see cref="TaskOutcomes"/>.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/instance-management")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize]
public sealed class InstanceManagementController(TaskService service, WorkflowInstanceService instances) : ControllerBase
{
    /// <summary>Press one of the current stage's buttons (the approver holding its task) on the submitted data.</summary>
    [HttpPost("actions")]
    [ProducesResponseType(typeof(Result<WorkflowInstanceResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Act([FromBody] InstanceActionRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await instances.ActAsync(User, request, ct));

    /// <summary>scope: assigned | available | history | all.</summary>
    [HttpGet("tasks")]
    [ProducesResponseType(typeof(Result<UserTaskQueryResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] UserTaskQueryScopeKind scope = UserTaskQueryScopeKind.Assigned, [FromQuery] UserTaskStatus? status = null,
        [FromQuery(Name = "workflow_instance_id")] string? workflowInstanceId = null, [FromQuery] string? cursor = null,
        [FromQuery] int limit = 50, [FromQuery(Name = "include_total_count")] bool includeTotalCount = false, CancellationToken ct = default) =>
        ApiResultHelper.Ok(await service.ListAsync(User, scope, status, workflowInstanceId, cursor, limit, includeTotalCount, ct));

    /// <summary>Task detail, including its actions (buttons) and allowedActions for the caller.</summary>
    [HttpGet("tasks/{taskId}")]
    [ProducesResponseType(typeof(Result<UserTaskDetail>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(string taskId, CancellationToken ct) => ApiResultHelper.Ok(await service.GetAsync(User, taskId, ct));

    [HttpGet("tasks/{taskId}/events")]
    [ProducesResponseType(typeof(Result<UserTaskEventsResult>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Events(string taskId, [FromQuery] string? cursor = null, [FromQuery] int limit = 50, CancellationToken ct = default) =>
        ApiResultHelper.Ok(await service.GetEventsAsync(User, taskId, cursor, limit, ct));

    [HttpPost("tasks/{taskId}/claim")]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Claim(string taskId, TaskCommandRequest request, CancellationToken ct) =>
        TaskOutcomes.From(await service.ClaimAsync(User, taskId, request, ct));

    [HttpPost("tasks/{taskId}/release")]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Release(string taskId, TaskCommandRequest request, CancellationToken ct) =>
        TaskOutcomes.From(await service.ReleaseAsync(User, taskId, request, ct));

    /// <summary>Reassign (owner or supervisor).</summary>
    [HttpPost("tasks/{taskId}/assign")]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Assign(string taskId, AssignTaskRequest request, CancellationToken ct) =>
        TaskOutcomes.From(await service.AssignAsync(User, taskId, request, ct));

    /// <summary>Press a task button. Elsa validates the data with the task's form provider.</summary>
    [HttpPost("tasks/{taskId}/complete")]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Complete(string taskId, CompleteTaskRequest request, CancellationToken ct) =>
        TaskOutcomes.From(await service.CompleteAsync(User, taskId, request, ct));
}
