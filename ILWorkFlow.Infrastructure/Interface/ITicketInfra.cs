using System.Security.Claims;
using System.Text.Json;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Tickets as Elsa stores them; see TicketInfra.</summary>
public interface ITicketInfra
{
    /// <summary>Starts a ticket on exactly <paramref name="definitionVersionId"/>; returns the Elsa instance id.</summary>
    Task<string> StartAsync(string definitionVersionId, string? correlationId, string requester, Dictionary<string, JsonElement> attributes, CancellationToken ct);
    Task<TicketResponse> ReadAsync(string id, CancellationToken ct);
    Task<TicketJournal> JournalAsync(string id, int skip, int take, CancellationToken ct);
    /// <summary>Every configuration version of the tenant with its setup.</summary>
    Task<IReadOnlyList<(string DefinitionVersionId, WorkflowSetup Setup)>> VersionsAsync(string tenantId, CancellationToken ct);
    /// <summary>Tickets of these versions, newest first, whose attributes hold every <paramref name="wanted"/> value.</summary>
    Task<TicketPage> ListAsync(string[] definitionVersionIds, IReadOnlyList<JsonProperty> wanted, int skip, int take, CancellationToken ct);
    /// <summary>The ticket's tasks that <paramref name="caller"/> may open, oldest first.</summary>
    Task<IReadOnlyList<TicketTask>> ReadableTasksAsync(ClaimsPrincipal caller, string tenantId, string id, CancellationToken ct);
}
