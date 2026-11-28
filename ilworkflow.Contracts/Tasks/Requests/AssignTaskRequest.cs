using System.ComponentModel.DataAnnotations;

namespace IlWorkflow.Contracts.Tasks.Requests;

/// <summary>Reassign a task to another user (owner or supervisor).</summary>
public sealed record AssignTaskRequest(
    [Required] string UserId, string? Reason, [Required] int? ExpectedRevision, [Required] string OperationId);
