using System.Text.Json;

namespace ILWorkFlow.Contracts.Tickets;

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

/// <summary>Which tickets to list. scope: monitored (workflows whose monitor_groups include you) or all (configurators).
/// attributes: only tickets whose attributes have every one of these values, for example { "region": "EU" }.</summary>
public sealed record TicketListRequest(string Scope = "monitored", JsonElement? Attributes = null, int Skip = 0, int Take = 50);

/// <summary>One page of tickets, newest first, with the total for the whole list.</summary>
public sealed record TicketPage(IReadOnlyList<TicketResponse> Items, long TotalCount);

/// <summary>One task of a ticket, as GET /api/v1/tickets/{id}/tasks lists it (open the task itself with GET /api/v1/instance-management/tasks/{id}).</summary>
/// <param name="Revision">Send it back as expected_revision when acting on the task.</param>
public sealed record TicketTask(string Id, string? Title, string Status, int Revision, string? AssigneeId, string? AssigneeName,
    DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt, string? CompletionActionKey);
