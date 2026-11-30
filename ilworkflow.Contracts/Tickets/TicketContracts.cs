using System.Text.Json;

namespace IlWorkflow.Contracts.Tickets;

/// <summary>Submit a ticket to the published version of a configured workflow. <c>attributes</c> is the ticket's business data.</summary>
public sealed record StartTicketRequest(string WorkflowDefinitionId, JsonElement? Attributes = null, string? CorrelationId = null);

/// <summary>A ticket's state. <c>status</c> is Elsa's instance status (Running, Finished, ...); the rest is the ticket output.</summary>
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

/// <summary>One step Elsa recorded while running the ticket, oldest first (for example a stage task started or completed).</summary>
public sealed record TicketJournalEntry(DateTimeOffset Timestamp, string? ActivityId, string? ActivityType, string? ActivityName, string? EventName, string? Message);

public sealed record TicketJournal(IReadOnlyList<TicketJournalEntry> Items, long TotalCount);
