using System.Text.Json;

namespace ILWorkFlow.Contracts.Tickets;

/// <summary>The ticket record an Elsa instance holds for routing (requester, current stage, last decision, attributes),
/// as TicketState reads it from the workflow output.</summary>
public sealed record TicketResponse(
    string Id,
    string WorkflowDefinitionId,
    int WorkflowVersion,
    string Status,
    string SubStatus,
    string? CorrelationId,
    string? Requester,
    string? CurrentStage,
    string? LastDecision,
    JsonElement? Attributes,
    int? AttributeRevision,
    JsonElement? AttributeHistory);
