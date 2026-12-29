using ILWorkFlow.Contracts.Tasks.Requests;
using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Elsa's task manager for one caller; see TaskInfra.</summary>
public interface ITaskInfra
{
    /// <summary>The workflows whose work the caller sees whoever holds it, as in their dashboard count: null for every workflow (a
    /// configurator), the monitored ones for a monitor whose role may view tasks, none for anyone else.</summary>
    Task<IReadOnlyList<string>?> EveryonesDefinitionsAsync(ClaimsPrincipal user, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct);
    /// <summary>The Elsa instance ids that have a task of this scope (Available or Pending, as the dashboard counts them), or for another
    /// scope any task, in <paramref name="status"/> when given. <paramref name="everyones"/>: see <see cref="EveryonesDefinitionsAsync"/>.</summary>
    Task<IReadOnlyList<string>> InstanceIdsAsync(ClaimsPrincipal user, TaskListScope scope, IReadOnlyList<string>? everyones, UserTaskStatus? status,
        string? workflowDefinitionId, CancellationToken ct);
    /// <summary>For each of these instances (Elsa id, our status) the one of those tasks its row shows, by Elsa instance id.</summary>
    Task<IReadOnlyDictionary<string, UserTaskSummary>> CurrentTasksAsync(ClaimsPrincipal user, TaskListScope scope, IReadOnlyList<string>? everyones,
        UserTaskStatus? status, IReadOnlyDictionary<string, string> instances, CancellationToken ct);
    /// <summary>Instances with a task of mine, per workflow definition: available (I could claim), pending (I hold, still open).</summary>
    Task<IReadOnlyList<(string Definition, int Available, int Pending)>> CountMineAsync(ClaimsPrincipal user, string? workflowDefinitionId, CancellationToken ct);
    /// <summary>Instances with anyone's task, per workflow definition: available (nobody holds them), pending (held). Definitions: the
    /// workflows this view covers (null: every workflow, for a configurator; a supervisor's monitored workflows). Null when the
    /// user may not see every task.</summary>
    Task<(IReadOnlyList<(string Definition, int Available, int Pending)> Counts, IReadOnlyList<string>? Definitions)?> CountAllAsync(
        ClaimsPrincipal user, string? workflowDefinitionId, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct);
    /// <summary>Elsa instance ids: WorkedOn, where I completed a task; Holding, where I hold an open task.</summary>
    Task<(IReadOnlyList<string> WorkedOn, IReadOnlyList<string> Holding)> MyInstancesAsync(ClaimsPrincipal user, CancellationToken ct);
    Task<UserTaskDetail?> GetAsync(ClaimsPrincipal user, string taskId, CancellationToken ct);
    Task<UserTaskOperationResult> ClaimAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string operationId, CancellationToken ct);
    Task<UserTaskOperationResult> ReleaseAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string operationId, CancellationToken ct);
    Task<UserTaskOperationResult> AssignAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string userId, string reason, string operationId, CancellationToken ct);
}
