using System.Text.Json;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Workflows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ILWorkFlow.API.Controllers;

/// <summary>
/// Task API: a thin wrapper over Elsa's <see cref="IUserTaskManager"/> that adds the <c>Result&lt;T&gt;</c> envelope and snake_case.
/// Elsa applies the access rules (candidates, owner, revisions, form validation). Command outcomes: see <see cref="TaskOutcomes"/>.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/tasks")]
[Produces("application/json")]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)] // written by the token check before any controller runs: no Result body
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(Result<object>), StatusCodes.Status500InternalServerError)]
[Authorize]
public sealed class TasksController(IUserTaskManager manager, IUserTaskIdentityResolver identities, IUserTaskParticipantDirectory people) : ControllerBase
{
    private static readonly JsonElement EmptyData = JsonSerializer.SerializeToElement(new { });

    /// <summary>scope: assigned | available | history | all.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(Result<UserTaskQueryResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] UserTaskQueryScopeKind scope = UserTaskQueryScopeKind.Assigned, [FromQuery] UserTaskStatus? status = null,
        [FromQuery(Name = "workflow_instance_id")] string? workflowInstanceId = null, [FromQuery] string? cursor = null,
        [FromQuery] int limit = 50, [FromQuery(Name = "include_total_count")] bool includeTotalCount = false, CancellationToken ct = default)
    {
        var query = new UserTaskQuery
        {
            Limit = Math.Clamp(limit, 1, 100), Cursor = cursor, WorkflowInstanceId = workflowInstanceId, IncludeTotalCount = includeTotalCount,
            Statuses = status is { } s ? [s] : [], Sort = "created", Descending = true
        };
        return ApiResultHelper.Ok(await manager.QueryAsync(query, scope, await ActorAsync(ct), ct));
    }

    /// <summary>Task detail, including its actions (buttons) and allowedActions for the caller.</summary>
    [HttpGet("{taskId}")]
    [ProducesResponseType(typeof(Result<UserTaskDetail>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(string taskId, CancellationToken ct) =>
        await manager.GetAsync("", taskId, await ActorAsync(ct), ct) is { } task ? ApiResultHelper.Ok(task) : throw new DomainException(ErrorCode.NotFound, "Task not found.");

    [HttpGet("{taskId}/events")]
    [ProducesResponseType(typeof(Result<UserTaskEventsResult>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Events(string taskId, [FromQuery] string? cursor = null, [FromQuery] int limit = 50, CancellationToken ct = default) =>
        await manager.GetEventsAsync("", taskId, cursor!, Math.Clamp(limit, 1, 100), await ActorAsync(ct), ct) is { } events ? ApiResultHelper.Ok(events) : throw new DomainException(ErrorCode.NotFound, "Task not found.");

    [HttpPost("{taskId}/claim")]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Claim(string taskId, TaskCommandRequest request, CancellationToken ct) =>
        TaskOutcomes.From(await manager.ClaimAsync("", taskId, new(request.ExpectedRevision!.Value, request.OperationId), await ActorAsync(ct), ct));

    [HttpPost("{taskId}/release")]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Release(string taskId, TaskCommandRequest request, CancellationToken ct) =>
        TaskOutcomes.From(await manager.ReleaseAsync("", taskId, new(request.ExpectedRevision!.Value, request.OperationId), await ActorAsync(ct), ct));

    /// <summary>Reassign (owner or supervisor). Elsa stores the new owner as given, so the display name is looked up first.</summary>
    [HttpPost("{taskId}/assign")]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Assign(string taskId, AssignTaskRequest request, CancellationToken ct)
    {
        var assignee = (await people.ResolveDisplayNamesAsync([TicketState.User(request.UserId)], ct)).Single();
        return TaskOutcomes.From(await manager.AssignAsync("", taskId, new(request.ExpectedRevision!.Value, assignee, request.Reason!, request.OperationId),
            await ActorAsync(ct), ct));
    }

    /// <summary>Press a task button. Elsa validates the data with the task's form provider.</summary>
    [HttpPost("{taskId}/complete")]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(Result<object>), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Complete(string taskId, CompleteTaskRequest request, CancellationToken ct)
    {
        // A review that changes the routing attributes must leave an audit row: only the workflow-instances API sends them.
        if (request.Data is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty("attributes", out _)
            && !string.Equals(request.ActionKey, TaskActionKeys.Resubmit, StringComparison.OrdinalIgnoreCase))
            throw Errors.Validation("Review decisions take no attributes here; use POST /api/v1/workflow-instances/{instance_number}/actions.");
        return TaskOutcomes.From(await manager.CompleteAsync("", taskId, new(request.ExpectedRevision!.Value, request.OperationId, request.ActionKey, request.Data ?? EmptyData),
            await ActorAsync(ct), ct));
    }

    private async Task<UserTaskActor> ActorAsync(CancellationToken ct) =>
        await identities.ResolveAsync(User, ct) ?? throw new DomainException(ErrorCode.Forbidden, "Unknown task user.");
}
