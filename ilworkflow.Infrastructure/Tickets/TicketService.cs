using System.Security.Claims;
using System.Text.Json;
using Elsa.Common.Entities;
using Elsa.Common.Models;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Filters;
using Elsa.Workflows.Models;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Filters;
using Elsa.Workflows.Runtime.OrderDefinitions;
using FluentValidation;
using IlWorkflow.Infrastructure.Configuration;
using IlWorkflow.Infrastructure.Persistence;
using IlWorkflow.Infrastructure.Workflows;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.Tickets;

/// <summary>
/// Ticket intake and reading. Elsa's engine runs the ticket (IWorkflowStarter, IWorkflowInstanceStore); this module decides
/// who may start or read one, pins the exact published version and checks the declared attributes.
/// Errors are thrown (<see cref="ApiException"/>, <see cref="ValidationException"/>) and become HTTP responses in the API.
/// </summary>
public sealed class TicketService(IWorkflowDefinitionStore definitions, IWorkflowInstanceStore instances, IWorkflowStarter starter,
    IWorkflowExecutionLogStore journal, ApplicationDbContext db, WorkflowAccessService access)
{
    /// <summary>Start a ticket on the published version. The requester is always <paramref name="caller"/>, never the request.</summary>
    public async Task<TicketResponse> StartAsync(ClaimsPrincipal caller, StartTicketRequest request, CancellationToken ct)
    {
        await new StartTicketRequestValidator().ValidateAndThrowAsync(request, ct);
        if (!PermissionChecks.HasPermission(caller, "workflows/definitions", "execute")) throw new ApiException(403, "Workflow execute permission is required.");
        var requester = caller.FindFirstValue(ClaimTypes.NameIdentifier) ?? caller.FindFirstValue("sub");
        if (string.IsNullOrWhiteSpace(requester)) throw new ApiException(403, "A stable authenticated user ID is required.");

        var definition = await definitions.FindAsync(new WorkflowDefinitionFilter { DefinitionId = request.WorkflowDefinitionId, VersionOptions = VersionOptions.Published }, ct)
            ?? throw new ApiException(404, "Published definition not found.");
        var row = await db.WorkflowConfigurations.AsNoTracking().SingleOrDefaultAsync(x => x.DefinitionVersionId == definition.Id, ct)
            ?? throw new ApiException(403, "Only configured published workflows can be submitted.");
        if (!row.Ready || !row.Frozen || WorkflowConfigurationService.Hash(definition.StringData) != row.DefinitionHash)
            throw new ApiException(409, "This workflow version is not fully published or was changed outside the configuration API.");

        // Only the attributes this version declares, each of its type.
        var sent = request.Attributes is { ValueKind: JsonValueKind.Object } a ? a : JsonSerializer.SerializeToElement(new { });
        await new TicketAttributesValidator(ConfigurationJson.Read<WorkflowSetup>(row.ConfigurationJson).Attributes).ValidateAndThrowAsync(sent, ct);

        var started = await starter.StartWorkflowAsync(new StartWorkflowRequest
        {
            // The exact version this configuration row belongs to: never a draft or a version published meanwhile.
            WorkflowDefinitionHandle = WorkflowDefinitionHandle.ByDefinitionVersionId(definition.Id),
            CorrelationId = request.CorrelationId,
            Input = TicketState.StartInput(requester, sent.Deserialize<Dictionary<string, JsonElement>>()!)
        }, ct);
        if (started.CannotStart) throw new ApiException(409, "The workflow could not be started.");
        return await ReadAsync(started.WorkflowInstanceId!, ct);
    }

    /// <summary>Read a ticket: supervisors, the requester, listed workflow supervisors and task participants only (else 404).</summary>
    public async Task<TicketResponse> GetAsync(ClaimsPrincipal caller, string id, CancellationToken ct)
    {
        await EnsureCanReadAsync(caller, id, ct);
        return await ReadAsync(id, ct);
    }

    /// <summary>The ticket's journey as Elsa recorded it, oldest first. Same read rule as the ticket itself.</summary>
    public async Task<TicketJournal> GetJournalAsync(ClaimsPrincipal caller, string id, int skip, int take, CancellationToken ct)
    {
        await EnsureCanReadAsync(caller, id, ct);
        var page = await journal.FindManyAsync(new WorkflowExecutionLogRecordFilter { WorkflowInstanceId = id },
            PageArgs.FromRange(Math.Max(skip, 0), Math.Clamp(take, 1, 500)),
            new WorkflowExecutionLogRecordOrder<long>(x => x.Sequence, OrderDirection.Ascending), ct);
        var items = page.Items.Select(x => new TicketJournalEntry(x.Timestamp, x.ActivityId, x.ActivityType, x.ActivityName, x.EventName, x.Message)).ToList();
        return new(items, page.TotalCount);
    }

    private async Task EnsureCanReadAsync(ClaimsPrincipal caller, string id, CancellationToken ct)
    {
        if (!await access.CanReadInstanceAsync(id, caller, ct)) throw new ApiException(404, "Ticket not found.");
    }

    private async Task<TicketResponse> ReadAsync(string id, CancellationToken ct) =>
        TicketState.ToResponse(await instances.FindAsync(new WorkflowInstanceFilter { Id = id }, ct) ?? throw new ApiException(404, "Ticket not found."));
}
