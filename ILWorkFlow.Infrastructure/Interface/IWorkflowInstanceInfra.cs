using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Contracts.WorkflowInstances;
using Microsoft.EntityFrameworkCore.Storage;
using ElsaUserTask = Elsa.UserTasks.Models.UserTask;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Which instances the task list shows (validated filters; created between the two dates, inclusive, in UTC). Statuses: all must
/// hold. DefinitionIds, ElsaInstanceIds: only these, when given. Involving: only those Me takes part in without holding a task, or of the
/// workflows in Everyones, as the dashboard counts. SortBy: an instance date or a searchable attribute; null is newest first.</summary>
public sealed record InstanceListFilter(string? WorkflowDefinitionId, string? InstanceNumber, IReadOnlyList<InstanceSearchFilter>? Filters,
    DateOnly? CreatedFrom, DateOnly? CreatedTo, IReadOnlyList<string> Statuses, IReadOnlyCollection<string>? DefinitionIds,
    IReadOnlyCollection<string>? ElsaInstanceIds,
    (Caller Me, IReadOnlyCollection<string> WorkedOn, IReadOnlyCollection<string> Holding, IReadOnlyCollection<string> Everyones)? Involving,
    string? SortBy, bool Descending);

/// <summary>Storage and Elsa operations of a workflow instance; see WorkflowInstanceInfra.</summary>
public interface IWorkflowInstanceInfra
{
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
    Task<WorkflowInstanceRecord?> FindAsync(string tenantId, string instanceNumber, CancellationToken ct);
    void AddSubmission(StageSubmission submission);
    Task<WorkflowInstanceRecord> CreateAsync(Caller me, string workflowDefinitionId, string definitionVersionId, CancellationToken ct);
    /// <summary>With <paramref name="mine"/> (Elsa instance ids I completed a task on, and where I hold an open task), only the instances I
    /// take part in; otherwise every instance I may list (all for a configurator; mine and monitored for anyone else).</summary>
    Task<Page<InstanceSummary>> SearchAsync(Caller me, InstanceSearchRequest request,
        (IReadOnlyCollection<string> WorkedOn, IReadOnlyCollection<string> Holding)? mine, CancellationToken ct);
    /// <summary>The workflow definitions whose monitor groups include <paramref name="me"/>.</summary>
    Task<IReadOnlyList<string>> MonitoredDefinitionsAsync(Caller me, CancellationToken ct);
    /// <summary>The workflow definitions <paramref name="me"/> may raise a ticket for now (their published version's requester rule).</summary>
    Task<IReadOnlyList<string>> RaisableDefinitionsAsync(Caller me, CancellationToken ct);
    /// <summary>Per workflow: the instances I take part in (raised by me, or a task I completed: <paramref name="workedOn"/>)
    /// that run (minus those where I hold an open task: <paramref name="holding"/>) and that completed. Drafts and cancelled count nowhere.</summary>
    Task<IReadOnlyList<(string Definition, int Running, int Completed)>> MyInstanceCountsAsync(Caller me, string? workflowDefinitionId,
        IReadOnlyCollection<string> workedOn, IReadOnlyCollection<string> holding, CancellationToken ct);
    /// <summary>Per workflow: every running and completed instance, of <paramref name="definitions"/> only when given.</summary>
    Task<IReadOnlyList<(string Definition, int Running, int Completed)>> AllInstanceCountsAsync(string tenantId, string? workflowDefinitionId,
        IReadOnlyCollection<string>? definitions, CancellationToken ct);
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
