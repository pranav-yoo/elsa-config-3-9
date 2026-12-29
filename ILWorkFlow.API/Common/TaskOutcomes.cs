using Elsa.UserTasks.Models;
using Microsoft.AspNetCore.Mvc;

namespace ILWorkFlow.API.Common;

/// <summary>
/// Every way a task command (claim, release, assign, complete) can end, as /api/v1/instance-management/tasks answers it:
/// <list type="bullet">
/// <item>202: accepted; the next task may take a moment to appear.</item>
/// <item>400 <c>validation_failed</c>: the decision data broke the stage's rules (from TicketFormProvider, with the messages).</item>
/// <item>400: Elsa refused the request itself (unknown action, missing reason, excluded assignee, ...).</item>
/// <item>403: the caller may see the task but not do this to it (for example a supervisor completing it).</item>
/// <item>404: no such task, or the caller may not see it. 413: request too large.</item>
/// <item>400 with another code: the task changed meanwhile (revision or state); reload it and retry.</item>
/// </list>
/// Elsa reports refusals as an operation result with a code; exceptions are mapped by ExceptionHandlingMiddleware.
/// </summary>
public static class TaskOutcomes
{
    // Elsa refusals caused by the request itself (wrong button, missing reason, invalid data), not by the task's state.
    private static readonly HashSet<string> RequestErrors =
        ["form-invalid", "form-required", "invalid-action", "reason-required", "reserved-action", "invalid-priority", "excluded-assignee", "cross-tenant-assignee"];

    public static ObjectResult From(UserTaskOperationResult result)
    {
        if (result.Accepted)
            return ApiResultHelper.Accepted(new { task = result.Task, operation = result.Operation }, "Accepted. The next task may take a moment to appear.");

        var code = result.ConflictCode ?? "conflict";
        var (status, message) = code switch
        {
            "not-found" => (StatusCodes.Status404NotFound, "Task not found."),
            // Elsa says "forbidden" both for a finished task (too late: 400) and for a caller without the right (403).
            "forbidden" when result.Task?.IsTerminal == true => (StatusCodes.Status400BadRequest, "The task is already finished or cancelled."),
            "forbidden" => (StatusCodes.Status403Forbidden, "You may not do this on this task."),
            "payload-too-large" => (StatusCodes.Status413PayloadTooLarge, "Request is too large."),
            _ when RequestErrors.Contains(code) => (StatusCodes.Status400BadRequest, $"The task refused this request ({code}). Check the action key and data."),
            _ => (StatusCodes.Status400BadRequest, "Conflict. Reload the task and retry.")
        };
        return ApiResultHelper.Create(status, new { code, task = result.Task, operation = result.Operation }, message);
    }
}
