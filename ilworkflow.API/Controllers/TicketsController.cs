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
using IlWorkflow.Infrastructure.Persistence;
using IlWorkflow.Infrastructure.Workflows;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.API.Controllers;

/// <summary>
/// Submit and read tickets. Elsa's own engine runs them (IWorkflowStarter, IWorkflowInstanceStore); this controller only
/// decides who may do it and pins the exact published version.
/// </summary>
[ApiController]
[Route("api/tickets")]
[Authorize]
public sealed class TicketsController(IWorkflowDefinitionStore definitions, IWorkflowInstanceStore instances, IWorkflowStarter starter,
    IWorkflowExecutionLogStore journal, ApplicationDbContext db, WorkflowAccessService access) : ControllerBase
{
    /// <summary>Start a ticket on the published version. The requester is always the caller; it is never read from the body.</summary>
    [HttpPost]
    [RequestSizeLimit(1024 * 1024)]
    public async Task<IActionResult> Start([FromBody] StartTicketRequest request, CancellationToken ct)
    {
        await new StartTicketRequestValidator().ValidateAndThrowAsync(request, ct);
        if (!PermissionChecks.HasPermission(User, "workflows/definitions", "execute")) throw new ApiException(403, "Workflow execute permission is required.");
        var requester = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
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
        var attributes = sent.Deserialize<Dictionary<string, JsonElement>>()!;
        var started = await starter.StartWorkflowAsync(new StartWorkflowRequest
        {
            // The exact version this configuration row belongs to: never a draft or a version published meanwhile.
            WorkflowDefinitionHandle = WorkflowDefinitionHandle.ByDefinitionVersionId(definition.Id),
            CorrelationId = request.CorrelationId,
            Input = new Dictionary<string, object> { [TicketState.Requester] = requester, [TicketState.Attributes] = attributes }
        }, ct);
        if (started.CannotStart) throw new ApiException(409, "The workflow could not be started.");
        return ApiResultHelper.Ok(await ReadAsync(started.WorkflowInstanceId!, ct));
    }

    /// <summary>Read a ticket: supervisors, the requester, listed workflow supervisors and task participants only.</summary>
    [HttpGet("{id}")]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        if (!await access.CanReadInstanceAsync(id, User, ct)) throw new ApiException(404, "Ticket not found.");
        return ApiResultHelper.Ok(await ReadAsync(id, ct));
    }

    /// <summary>The ticket's journey as Elsa recorded it, oldest first. Same read rule as the ticket itself.</summary>
    [HttpGet("{id}/journal")]
    public async Task<IActionResult> Journal(string id, [FromQuery] int skip = 0, [FromQuery] int take = 100, CancellationToken ct = default)
    {
        if (!await access.CanReadInstanceAsync(id, User, ct)) throw new ApiException(404, "Ticket not found.");
        var page = await journal.FindManyAsync(new WorkflowExecutionLogRecordFilter { WorkflowInstanceId = id },
            PageArgs.FromRange(Math.Max(skip, 0), Math.Clamp(take, 1, 500)),
            new WorkflowExecutionLogRecordOrder<long>(x => x.Sequence, OrderDirection.Ascending), ct);
        var items = page.Items.Select(x => new TicketJournalEntry(x.Timestamp, x.ActivityId, x.ActivityType, x.ActivityName, x.EventName, x.Message)).ToList();
        return ApiResultHelper.Ok(new TicketJournal(items, page.TotalCount));
    }

    private async Task<TicketResponse> ReadAsync(string id, CancellationToken ct)
    {
        var instance = await instances.FindAsync(new WorkflowInstanceFilter { Id = id }, ct) ?? throw new ApiException(404, "Ticket not found.");
        var output = instance.WorkflowState.Output;
        string? Text(string key) => output.TryGetValue(key, out var value) ? value?.ToString() : null;
        JsonElement? Json(string key) => output.TryGetValue(key, out var value) ? JsonSerializer.SerializeToElement(value) : null;
        return new(instance.Id, instance.DefinitionId, instance.Version, instance.Status.ToString(), instance.SubStatus.ToString(),
            instance.CorrelationId, Text(TicketState.Requester), Text(TicketState.CurrentStage), Text(TicketState.LastDecision),
            Json(TicketState.Attributes), int.TryParse(Text(TicketState.AttributeRevision), out var revision) ? revision : null,
            Json(TicketState.AttributeHistory));
    }
}
