using System.Text.Json;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using IlWorkflow.Infrastructure.Workflows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IlWorkflow.API.Controllers;

/// <summary>
/// Task API: a thin wrapper over Elsa's <see cref="IUserTaskManager"/> that adds the <c>Result&lt;T&gt;</c> envelope and snake_case.
/// Elsa applies the access rules (candidates, owner, revisions, form validation). Commands return 202 (accepted), 400 (bad action or data), 404 or 409 (the task changed: reload and retry).
/// </summary>
[ApiController]
[Route("api/tasks")]
[Authorize]
public sealed class TasksController(IUserTaskManager manager, IUserTaskIdentityResolver identities, IUserTaskParticipantDirectory people) : ControllerBase
{
    private static readonly JsonElement EmptyData = JsonSerializer.SerializeToElement(new { });

    /// <summary>scope: assigned | available | history | all.</summary>
    [HttpGet]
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
    public async Task<IActionResult> Get(string taskId, CancellationToken ct) =>
        await manager.GetAsync("", taskId, await ActorAsync(ct), ct) is { } task ? ApiResultHelper.Ok(task) : NotFound();

    [HttpGet("{taskId}/events")]
    public async Task<IActionResult> Events(string taskId, [FromQuery] string? cursor = null, [FromQuery] int limit = 50, CancellationToken ct = default) =>
        await manager.GetEventsAsync("", taskId, cursor!, Math.Clamp(limit, 1, 100), await ActorAsync(ct), ct) is { } events ? ApiResultHelper.Ok(events) : NotFound();

    [HttpPost("{taskId}/claim")]
    public async Task<IActionResult> Claim(string taskId, TaskCommandRequest request, CancellationToken ct) =>
        Send(await manager.ClaimAsync("", taskId, new(request.ExpectedRevision!.Value, request.OperationId), await ActorAsync(ct), ct));

    [HttpPost("{taskId}/release")]
    public async Task<IActionResult> Release(string taskId, TaskCommandRequest request, CancellationToken ct) =>
        Send(await manager.ReleaseAsync("", taskId, new(request.ExpectedRevision!.Value, request.OperationId), await ActorAsync(ct), ct));

    /// <summary>Reassign (owner or supervisor). Elsa stores the new owner as given, so the display name is looked up first.</summary>
    [HttpPost("{taskId}/assign")]
    public async Task<IActionResult> Assign(string taskId, AssignTaskRequest request, CancellationToken ct)
    {
        var assignee = (await people.ResolveDisplayNamesAsync([TicketState.User(request.UserId)], ct)).Single();
        return Send(await manager.AssignAsync("", taskId, new(request.ExpectedRevision!.Value, assignee, request.Reason!, request.OperationId),
            await ActorAsync(ct), ct));
    }

    /// <summary>Press a task button. Elsa validates the data with the task's form provider.</summary>
    [HttpPost("{taskId}/complete")]
    public async Task<IActionResult> Complete(string taskId, CompleteTaskRequest request, CancellationToken ct) =>
        Send(await manager.CompleteAsync("", taskId, new(request.ExpectedRevision!.Value, request.OperationId, request.ActionKey, request.Data ?? EmptyData),
            await ActorAsync(ct), ct));

    private async Task<UserTaskActor> ActorAsync(CancellationToken ct) =>
        await identities.ResolveAsync(User, ct) ?? throw new ApiException(403, "Unknown task user.");

    // Elsa refusals caused by the request itself (wrong button, missing reason, invalid data), not by the task's state.
    private static readonly HashSet<string> RequestErrors =
        ["form-invalid", "form-required", "invalid-action", "reason-required", "reserved-action", "invalid-priority", "excluded-assignee", "cross-tenant-assignee"];

    private static ObjectResult Send(UserTaskOperationResult result)
    {
        if (result.Accepted)
            return ApiResultHelper.Accepted(new { task = result.Task, operation = result.Operation }, "Accepted. The next task may take a moment to appear.");

        var code = result.ConflictCode ?? "conflict";
        var (status, message) = code switch
        {
            "not-found" => (StatusCodes.Status404NotFound, "Task not found."),
            "payload-too-large" => (StatusCodes.Status413PayloadTooLarge, "Request is too large."),
            _ when RequestErrors.Contains(code) => (StatusCodes.Status400BadRequest, $"The task refused this request ({code}). Check the action key and data."),
            _ => (StatusCodes.Status409Conflict, "Conflict. Reload the task and retry.")
        };
        return ApiResultHelper.Create(status, new { code, task = result.Task, operation = result.Operation }, message);
    }
}
