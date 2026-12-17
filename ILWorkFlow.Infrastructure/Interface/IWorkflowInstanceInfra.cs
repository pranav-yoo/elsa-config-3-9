using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Contracts.WorkflowInstances;
using Microsoft.EntityFrameworkCore.Storage;
using ElsaUserTask = Elsa.UserTasks.Models.UserTask;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Storage and Elsa operations of a workflow instance; see WorkflowInstanceInfra.</summary>
public interface IWorkflowInstanceInfra
{
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
    Task<WorkflowInstanceRecord?> FindAsync(string tenantId, string instanceNumber, CancellationToken ct);
    void AddSubmission(StageSubmission submission);
    Task<WorkflowInstanceRecord> CreateAsync(Caller me, string workflowDefinitionId, string definitionVersionId, CancellationToken ct);
    Task<Page<InstanceSummary>> SearchAsync(Caller me, InstanceSearchRequest request, CancellationToken ct);
    /// <summary>The workflow definitions whose monitor groups include <paramref name="me"/>.</summary>
    Task<IReadOnlyList<string>> MonitoredDefinitionsAsync(Caller me, CancellationToken ct);
    /// <summary>The workflow definitions <paramref name="me"/> may raise a ticket for now (their published version's requester rule).</summary>
    Task<IReadOnlyList<string>> RaisableDefinitionsAsync(Caller me, CancellationToken ct);
    /// <summary>My started tickets per workflow definition: open (running) and completed.</summary>
    /// <summary>One searchable attribute's indexed value per started instance, by Elsa instance id (instances without one are absent).</summary>
    Task<IReadOnlyDictionary<string, InstanceSearchRow>> SortValuesAsync(string tenantId, IReadOnlyCollection<string> elsaInstanceIds, string attributeKey, CancellationToken ct);
    Task<IReadOnlyList<(string Definition, int Open, int Completed)>> MyTicketCountsAsync(Caller me, string? workflowDefinitionId, CancellationToken ct);
    /// <summary>The Elsa instance ids of the tenant's started instances matching every given condition (validated filters).</summary>
    Task<IReadOnlyList<string>> ElsaInstanceIdsAsync(string tenantId, string? workflowDefinitionId, string? instanceNumber,
        IReadOnlyList<InstanceSearchFilter>? filters, CancellationToken ct);
    /// <summary>The tenant's instances behind these Elsa instance ids.</summary>
    Task<IReadOnlyList<WorkflowInstanceRecord>> ByElsaInstanceIdsAsync(string tenantId, IReadOnlyCollection<string> elsaInstanceIds, CancellationToken ct);
    /// <summary>The instance's audit rows, oldest first.</summary>
    Task<IReadOnlyList<StageSubmission>> HistoryAsync(string instanceNumber, CancellationToken ct);
    /// <summary>Cancels the instance's Elsa run (and its open tasks); false when Elsa did not.</summary>
    Task<bool> CancelElsaAsync(WorkflowInstanceRecord row, CancellationToken ct);
    Task<UserTaskActor> ActorAsync(ClaimsPrincipal user, CancellationToken ct);
    Task<IReadOnlyList<ElsaUserTask>> OpenTasksAsync(WorkflowInstanceRecord row, UserTaskActor actor, CancellationToken ct);
    Task<WorkflowSetup> SetupAsync(WorkflowInstanceRecord row, CancellationToken ct);
    Task ReplaceSearchRowsAsync(WorkflowInstanceRecord row, IEnumerable<AttributeConfigurationAttribute> attributes,
        IReadOnlyDictionary<string, JsonElement> values, CancellationToken ct);
    Task StartAsync(WorkflowInstanceRecord row, Dictionary<string, JsonElement> attributes, CancellationToken ct);
    Task CompleteAsync(ClaimsPrincipal user, ElsaUserTask task, string actionKey, Dictionary<string, object> data, long submissionId, CancellationToken ct);
    Task<string[]?> FollowElsaAsync(WorkflowInstanceRecord row, ClaimsPrincipal user, CancellationToken ct);
}
