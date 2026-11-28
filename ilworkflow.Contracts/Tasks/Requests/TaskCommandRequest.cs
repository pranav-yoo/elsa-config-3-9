using System.ComponentModel.DataAnnotations;

namespace IlWorkflow.Contracts.Tasks.Requests;

/// <summary>Body of claim and release. Send the task's current revision and a fresh operation ID (reuse it to retry the same command).</summary>
public sealed record TaskCommandRequest([Required] int? ExpectedRevision, [Required] string OperationId);
