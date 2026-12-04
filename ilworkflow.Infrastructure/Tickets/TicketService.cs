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
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using IlWorkflow.Infrastructure.Configuration;
using IlWorkflow.Infrastructure.Groups;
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
    IWorkflowExecutionLogStore journal, IUserTaskRepository tasks, IUserTaskIdentityResolver identities, IUserTaskAccessPolicy taskAccess,
    ApplicationDbContext db, WorkflowAccessService access)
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

        var setup = ConfigurationJson.Read<WorkflowSetup>(row.ConfigurationJson);
        // requester_groups: when given, only their members (and configurators) may raise tickets for this workflow.
        if (setup.RequesterGroups is { Length: > 0 } allowed && !PermissionChecks.IsConfigurator(caller) && !allowed.Any(GroupClaims.Of(caller).Contains))
            throw new ApiException(403, "Only members of this workflow's requester groups can raise tickets for it.");

        // Only the attributes this version declares, each of its type.
        var sent = request.Attributes is { ValueKind: JsonValueKind.Object } a ? a : JsonSerializer.SerializeToElement(new { });
        await new TicketAttributesValidator(setup.Attributes).ValidateAndThrowAsync(sent, ct);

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

    /// <summary>Read a ticket: configurators, the requester, the workflow's monitors and task participants only (else 404).</summary>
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

    /// <summary>
    /// A page of tickets, newest first. scope "monitored": tickets of workflow versions whose monitor_groups include one of
    /// the caller's groups. scope "all": every ticket (configurators only). attributes: only tickets whose attributes have
    /// every one of these values (exact JSON match).
    /// </summary>
    public async Task<TicketPage> ListAsync(ClaimsPrincipal caller, TicketListRequest request, CancellationToken ct)
    {
        var scope = request.Scope;
        var tenant = caller.FindFirstValue("tenant") ?? "";
        // shortcut: reads every configuration row of the tenant (one per version); fine for hundreds of versions, index monitor groups if that grows.
        var versions = await db.WorkflowConfigurations.AsNoTracking().Where(x => x.TenantId == tenant)
            .Select(x => new { x.DefinitionVersionId, x.ConfigurationJson }).ToListAsync(ct);

        string[] versionIds;
        if (scope == "all")
        {
            if (!PermissionChecks.IsConfigurator(caller)) throw new ApiException(403, "Only configurators can list every ticket.");
            versionIds = versions.Select(x => x.DefinitionVersionId).ToArray();
        }
        else if (scope == "monitored")
        {
            var groups = GroupClaims.Of(caller);
            versionIds = versions.Where(x => (ConfigurationJson.Read<WorkflowSetup>(x.ConfigurationJson).MonitorGroups ?? []).Any(groups.Contains))
                .Select(x => x.DefinitionVersionId).ToArray();
        }
        else throw new ApiException(400, "scope must be monitored or all.");

        if (request.Attributes is { ValueKind: not (JsonValueKind.Object or JsonValueKind.Null or JsonValueKind.Undefined) })
            throw new ApiException(400, "attributes must be an object.");
        if (versionIds.Length == 0) return new([], 0);

        var filter = new WorkflowInstanceFilter { DefinitionVersionIds = versionIds };
        var newestFirst = new WorkflowInstanceOrder<DateTimeOffset>(x => x.CreatedAt, OrderDirection.Descending);
        var skip = Math.Max(request.Skip, 0);
        var take = Math.Clamp(request.Take, 1, 100);
        var wanted = request.Attributes is { ValueKind: JsonValueKind.Object } w ? w.EnumerateObject().ToList() : [];
        if (wanted.Count == 0)
        {
            // Elsa's own store does the filtering, paging and counting.
            var page = await instances.FindManyAsync(filter, PageArgs.FromRange(skip, take), newestFirst, ct);
            return new(page.Items.Select(TicketState.ToResponse).ToList(), page.TotalCount);
        }

        // Attributes live inside Elsa's serialized workflow state, which its store cannot query: filter in memory.
        // shortcut: loads every ticket of these versions; fine for thousands, add an indexed attributes table if that grows.
        var matching = (await instances.FindManyAsync(filter, newestFirst, ct)).Select(TicketState.ToResponse)
            .Where(ticket => ticket.Attributes is { ValueKind: JsonValueKind.Object } has && wanted.All(pair =>
                has.TryGetProperty(pair.Name, out var value) && JsonElement.DeepEquals(value, pair.Value)))
            .ToList();
        return new(matching.Skip(skip).Take(take).ToList(), matching.Count);
    }

    /// <summary>The tasks of a ticket that the caller may read (the same rule as opening each task), oldest first.</summary>
    public async Task<IReadOnlyList<TicketTask>> GetTasksAsync(ClaimsPrincipal caller, string id, CancellationToken ct)
    {
        await EnsureCanReadAsync(caller, id, ct);
        var tenant = caller.FindFirstValue("tenant") ?? "";
        var actor = await identities.ResolveAsync(caller, ct) ?? throw new ApiException(403, "Unknown task user.");
        // Elsa's list cannot be scoped to "tasks I may read", so read the ticket's tasks and keep only those the caller could open
        // (Elsa's own rules plus the monitor grant, see TaskAccessPolicy).
        // shortcut: at most 100 tasks per ticket; page this if tickets ever get that many tasks.
        var scope = new UserTaskQueryScope(tenant, actor.Subject, [], IsManager: true, UserTaskQueryScopeKind.All, ExcludeBlocking: false);
        var result = await tasks.QueryAsync(new UserTaskQuery { TenantId = tenant, Scope = scope, WorkflowInstanceId = id, Limit = 100, Sort = "created" }, ct);
        var readable = new List<Elsa.UserTasks.Models.UserTask>();
        foreach (var task in result.Items)
            if (await taskAccess.AuthorizeAsync(task, actor, UserTaskAccessOperation.ReadSummary, ct)) readable.Add(task);
        return readable.Select(task => new TicketTask(task.Id, task.Title, task.Status.ToString(), task.Revision, task.Assignee?.Id, task.Assignee?.DisplayName,
            task.CreatedAt, task.CompletedAt, task.CompletionActionKey)).ToList();
    }

    private async Task EnsureCanReadAsync(ClaimsPrincipal caller, string id, CancellationToken ct)
    {
        if (!await access.CanReadInstanceAsync(id, caller, ct)) throw new ApiException(404, "Ticket not found.");
    }

    private async Task<TicketResponse> ReadAsync(string id, CancellationToken ct) =>
        TicketState.ToResponse(await instances.FindAsync(new WorkflowInstanceFilter { Id = id }, ct) ?? throw new ApiException(404, "Ticket not found."));
}
