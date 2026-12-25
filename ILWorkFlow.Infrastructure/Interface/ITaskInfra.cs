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
    /// <summary>Elsa's task list for the caller's scope with <paramref name="filter"/> added. <paramref name="everyones"/>
    /// (<see cref="EveryonesDefinitionsAsync"/>): the workflows listed whoever holds the task, null for every one; elsewhere the caller's
    /// own tasks, except for scope All (403 when there are none).</summary>
    Task<(IReadOnlyList<UserTaskSummary> Items, int TotalCount)> ListAsync(ClaimsPrincipal user, UserTaskQuery query,
        TaskListScope scope, TaskFilter filter, IReadOnlyList<string>? everyones, int pageNo, int pageSize,
        Func<IReadOnlyList<(string Id, string? InstanceId)>, CancellationToken, Task<IReadOnlyList<string>>>? reorder, CancellationToken ct);
    /// <summary>My tasks per workflow definition: available (I could claim), pending (I hold, still open).</summary>
    Task<IReadOnlyList<(string Definition, int Available, int Pending)>> CountMineAsync(ClaimsPrincipal user, string? workflowDefinitionId, CancellationToken ct);
    /// <summary>Everyone's tasks per workflow definition: available (nobody holds them), pending (held). Definitions: the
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
