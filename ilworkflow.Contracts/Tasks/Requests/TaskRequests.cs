using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace IlWorkflow.Contracts.Tasks.Requests;

/// <summary>Body of claim and release. Send the task's current revision and a fresh operation ID (reuse it to retry the same command).</summary>
public sealed record TaskCommandRequest([Required] int? ExpectedRevision, [Required] string OperationId);

/// <summary>Reassign a task to another user (owner or supervisor).</summary>
public sealed record AssignTaskRequest(
    [Required] string UserId, string? Reason, [Required] int? ExpectedRevision, [Required] string OperationId);

/// <summary>Press a task button. <c>ActionKey</c> is a key configured on the stage (or RESUBMIT); <c>Data</c> carries the reason or comment.</summary>
public sealed record CompleteTaskRequest(
    [Required] string ActionKey, JsonElement? Data, [Required] int? ExpectedRevision, [Required] string OperationId);
