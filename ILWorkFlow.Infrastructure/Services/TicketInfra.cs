using System.Security.Claims;
using System.Text.Json;
using Elsa.Common.Entities;
using Elsa.Common.Models;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Filters;
using Elsa.Workflows.Models;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Filters;
using Elsa.Workflows.Runtime.OrderDefinitions;
using ILWorkFlow.Infrastructure.Persistence;
using ILWorkFlow.Infrastructure.Workflows;
using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.Services;

/// <summary>Tickets as Elsa stores them: start, read, journal, list and the readable tasks. Who may do what is decided by the
/// Application's TicketService.</summary>
public sealed class TicketInfra(IWorkflowInstanceStore instances, IWorkflowStarter starter, IWorkflowExecutionLogStore journal,
    IUserTaskRepository tasks, IUserTaskIdentityResolver identities, IUserTaskAccessPolicy taskAccess, WorkFlowDbContext db) : ITicketInfra
{
    public async Task<string> StartAsync(string definitionVersionId, string? correlationId, string requester,
        Dictionary<string, JsonElement> attributes, CancellationToken ct)
    {
        var started = await starter.StartWorkflowAsync(new StartWorkflowRequest
        {
            // The exact version this configuration row belongs to: never a draft or a version published meanwhile.
            WorkflowDefinitionHandle = WorkflowDefinitionHandle.ByDefinitionVersionId(definitionVersionId),
            CorrelationId = correlationId,
            Input = TicketState.StartInput(requester, attributes)
        }, ct);
        if (started.CannotStart) throw new DomainException(ErrorCode.Conflict, "The workflow could not be started.");
        return started.WorkflowInstanceId!;
    }

    public async Task<TicketResponse> ReadAsync(string id, CancellationToken ct) =>
        TicketState.ToResponse(await instances.FindAsync(new WorkflowInstanceFilter { Id = id }, ct) ?? throw new DomainException(ErrorCode.NotFound, "Ticket not found."));

    public async Task<TicketJournal> JournalAsync(string id, int skip, int take, CancellationToken ct)
    {
        var page = await journal.FindManyAsync(new WorkflowExecutionLogRecordFilter { WorkflowInstanceId = id },
            PageArgs.FromRange(skip, take), new WorkflowExecutionLogRecordOrder<long>(x => x.Sequence, OrderDirection.Ascending), ct);
        var items = page.Items.Select(x => new TicketJournalEntry(x.Timestamp, x.ActivityId, x.ActivityType, x.ActivityName, x.EventName, x.Message)).ToList();
        return new(items, page.TotalCount);
    }

    // shortcut: reads every configuration row of the tenant (one per version); fine for hundreds of versions, index monitor groups if that grows.
    public async Task<IReadOnlyList<(string DefinitionVersionId, WorkflowSetup Setup)>> VersionsAsync(string tenantId, CancellationToken ct) =>
        (await db.WorkflowConfigurations.AsNoTracking().Where(x => x.TenantId == tenantId)
            .Select(x => new { x.DefinitionVersionId, x.ConfigurationJson }).ToListAsync(ct))
        .Select(x => (x.DefinitionVersionId, ConfigurationJson.Read<WorkflowSetup>(x.ConfigurationJson))).ToList();

    public async Task<TicketPage> ListAsync(string[] definitionVersionIds, IReadOnlyList<JsonProperty> wanted, int skip, int take, CancellationToken ct)
    {
        var filter = new WorkflowInstanceFilter { DefinitionVersionIds = definitionVersionIds };
        var newestFirst = new WorkflowInstanceOrder<DateTimeOffset>(x => x.CreatedAt, OrderDirection.Descending);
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

    public async Task<IReadOnlyList<TicketTask>> ReadableTasksAsync(ClaimsPrincipal caller, string tenantId, string id, CancellationToken ct)
    {
        var actor = await identities.ResolveAsync(caller, ct) ?? throw new DomainException(ErrorCode.Forbidden, "Unknown task user.");
        // Elsa's list cannot be scoped to "tasks I may read", so read the ticket's tasks and keep only those the caller could open
        // (Elsa's own rules plus the monitor grant, see TaskAccessPolicy).
        // shortcut: at most 100 tasks per ticket; page this if tickets ever get that many tasks.
        var scope = new UserTaskQueryScope(tenantId, actor.Subject, [], IsManager: true, UserTaskQueryScopeKind.All, ExcludeBlocking: false);
        var result = await tasks.QueryAsync(new UserTaskQuery { TenantId = tenantId, Scope = scope, WorkflowInstanceId = id, Limit = 100, Sort = "created" }, ct);
        var readable = new List<UserTask>();
        foreach (var task in result.Items)
            if (await taskAccess.AuthorizeAsync(task, actor, UserTaskAccessOperation.ReadSummary, ct)) readable.Add(task);
        return readable.Select(task => new TicketTask(task.Id, task.Title, task.Status.ToString(), task.Revision, task.Assignee?.Id, task.Assignee?.DisplayName,
            task.CreatedAt, task.CompletedAt, task.CompletionActionKey)).ToList();
    }
}
