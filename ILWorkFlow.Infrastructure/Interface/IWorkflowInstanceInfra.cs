using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Contracts.WorkflowInstances;
using Microsoft.EntityFrameworkCore.Storage;
using ElsaUserTask = Elsa.UserTasks.Models.UserTask;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Whose running and completed instances: those Me raised or worked on, and everyone's of the workflows in Everyones (null: every
/// workflow), without those Waiting for me (an open task I hold or could claim). WorkedOn and Waiting are Elsa instance ids.</summary>
public sealed record InstanceInvolvement(Caller Me, IReadOnlyCollection<string> WorkedOn, IReadOnlyCollection<string> Waiting, IReadOnlyCollection<string>? Everyones);

/// <summary>Which instances the task list shows (validated filters; created between the two dates, inclusive, in UTC). Statuses: all must
/// hold. DefinitionIds, ElsaInstanceIds: only these, when given. Involving: only the
/// running and completed instances the dashboard counts for that caller. SortBy: an instance date or a searchable attribute; null is newest first.</summary>
public sealed record InstanceListFilter(string? WorkflowDefinitionId, string? InstanceNumber, IReadOnlyList<InstanceSearchFilter>? Filters,
    DateOnly? CreatedFrom, DateOnly? CreatedTo, IReadOnlyList<string> Statuses, IReadOnlyCollection<string>? DefinitionIds,
    IReadOnlyCollection<string>? ElsaInstanceIds,
    InstanceInvolvement? Involving,
    string? SortBy, bool Descending);

/// <summary>Storage and Elsa operations of a workflow instance; see WorkflowInstanceInfra.</summary>
public interface IWorkflowInstanceInfra
{
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
    Task<WorkflowInstanceRecord?> FindAsync(string tenantId, string instanceNumber, CancellationToken ct);
    void AddSubmission(StageSubmission submission);
    Task<WorkflowInstanceRecord> CreateAsync(Caller me, string workflowDefinitionId, string definitionVersionId, CancellationToken ct);
    /// <summary>With <paramref name="mine"/>, only the instances I take part in that do not wait for me; otherwise every instance I may list (all for a configurator; mine and monitored for anyone else).</summary>
    Task<Page<InstanceSummary>> SearchAsync(Caller me, InstanceSearchRequest request,
        InstanceInvolvement? mine, CancellationToken ct);
    /// <summary>The workflow definitions whose monitor groups include <paramref name="me"/>.</summary>
    Task<IReadOnlyList<string>> MonitoredDefinitionsAsync(Caller me, CancellationToken ct);
    /// <summary>The workflow definitions <paramref name="me"/> may raise a ticket for now (their published version's requester rule).</summary>
    Task<IReadOnlyList<string>> RaisableDefinitionsAsync(Caller me, CancellationToken ct);
    /// <summary>Per workflow: the running and completed instances of <paramref name="involving"/>. Drafts and cancelled count nowhere.</summary>
    Task<IReadOnlyList<(string Definition, int Running, int Completed)>> InstanceCountsAsync(string? workflowDefinitionId, InstanceInvolvement involving, CancellationToken ct);
    /// <summary>One page of the tenant's started instances matching every given condition, sorted, and how many match in all.</summary>
    Task<(IReadOnlyList<WorkflowInstanceRecord> Rows, int Total)> ListAsync(string tenantId, InstanceListFilter wanted, int pageNo, int pageSize, CancellationToken ct);
    /// <summary>The instance's audit rows, oldest first.</summary>
    Task<IReadOnlyList<StageSubmission>> HistoryAsync(string instanceNumber, CancellationToken ct);
    /// <summary>Cancels the instance's Elsa run (and its open tasks); false when Elsa did not.</summary>
    Task<bool> CancelElsaAsync(WorkflowInstanceRecord row, CancellationToken ct);
    Task<UserTaskActor> ActorAsync(ClaimsPrincipal user, CancellationToken ct);
    Task<IReadOnlyList<ElsaUserTask>> OpenTasksAsync(WorkflowInstanceRecord row, UserTaskActor actor, CancellationToken ct);
    Task<WorkflowSetup> SetupAsync(WorkflowInstanceRecord row, CancellationToken ct);
    Task ReplaceSearchRowsAsync(string instanceNumber, string workflowDefinitionId, IEnumerable<AttributeConfigurationAttribute> attributes,
        IReadOnlyDictionary<string, JsonElement> values, CancellationToken ct);
    Task StartAsync(WorkflowInstanceRecord row, Dictionary<string, JsonElement> attributes, CancellationToken ct);
    Task CompleteAsync(ClaimsPrincipal user, ElsaUserTask task, string actionKey, Dictionary<string, object> data, string operationId, CancellationToken ct);
    Task<string[]?> FollowElsaAsync(WorkflowInstanceRecord row, ClaimsPrincipal user, CancellationToken ct);
}
