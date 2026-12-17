using Microsoft.AspNetCore.Mvc.ModelBinding;
using Elsa.UserTasks.Models;
using ILWorkFlow.Contracts.WorkflowInstances;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;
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

    /// <summary>Cancel the whole instance (its Elsa run and every open task), with a required remark. Configurators, and
    /// monitors of the workflow whose role may cancel.</summary>
    [HttpPost("cancel")]
    [ProducesResponseType(typeof(Result<WorkflowInstanceResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel([FromBody] CancelInstanceRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await instances.CancelAsync(User, request, ct));

    /// <summary>The caller's tasks, newest first, each with its workflow instance number and dashboard attributes (layout
    /// order, submitted values). scope: Assigned | Available | History | All; filters combine with AND.</summary>
    [HttpPost("tasks")]
    [ProducesResponseType(typeof(Result<TaskListPage>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromBody] TaskListRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await service.ListAsync(User, request, ct));

    /// <summary>What POST tasks can filter on for one workflow: scopes, statuses, operators, and its searchable attributes with
    /// the operators each supports. From the newest published version; 404 when nothing is published.</summary>
    [HttpPost("task-filters")]
    [ProducesResponseType(typeof(Result<TaskFilterOptions>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Filters([FromBody] TaskFiltersRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await service.FiltersAsync(request.WorkflowDefinitionId, ct));

    /// <summary>Counts per workflow. scope mine (default): every workflow I can raise or am in; available = tasks I could
    /// claim (null when my role cannot claim), pending = tasks I hold + my running tickets, completed = tasks I completed +
    /// my completed tickets. scope all (configurator: every task; monitor: the workflows they monitor): available, pending
    /// (held), completed tasks.</summary>
    [HttpPost("dashboard-count")]
    [ProducesResponseType(typeof(Result<DashboardCount>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Count([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] DashboardCountRequest? request, CancellationToken ct) =>
        ApiResultHelper.Ok(await service.CountAsync(User, request?.Scope ?? DashboardScope.Mine, request?.WorkflowDefinitionId, ct));

    /// <summary>Task detail, including its actions (buttons) and allowedActions for the caller.</summary>
    [HttpPost("tasks/get")]
    [ProducesResponseType(typeof(Result<UserTaskDetail>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromBody] GetTaskRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await service.GetAsync(User, request.TaskId, ct));

    /// <summary>The task's events (its audit), a page at a time: send next_cursor back as cursor.</summary>
    [HttpPost("tasks/events")]
    [ProducesResponseType(typeof(Result<UserTaskEventsResult>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Events([FromBody] TaskEventsRequest request, CancellationToken ct) =>
        ApiResultHelper.Ok(await service.GetEventsAsync(User, request.TaskId, request.Cursor, request.Limit, ct));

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
}
