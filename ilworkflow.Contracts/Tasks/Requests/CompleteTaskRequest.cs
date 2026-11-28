using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace IlWorkflow.Contracts.Tasks.Requests;

/// <summary>Press a task button. <c>ActionKey</c> is a key configured on the stage (or RESUBMIT); <c>Data</c> carries the reason or comment.</summary>
public sealed record CompleteTaskRequest(
    [Required] string ActionKey, JsonElement? Data, [Required] int? ExpectedRevision, [Required] string OperationId);
