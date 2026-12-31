using ILWorkFlow.Contracts.Tasks.Requests;
using System.Security.Claims;
using System.Text.Json;
using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Elsa instance ids: WorkedOn, where I completed a task; Waiting, where an open task waits for me (I hold it or may claim it).
/// Available (nobody holds the task, I am a candidate) and Pending (I hold it) are the waiting ones by workflow, each instance once.</summary>
public sealed record MyInstances(IReadOnlyList<string> WorkedOn, IReadOnlyList<string> Waiting,
    IReadOnlyList<(string Definition, string InstanceId)> Available, IReadOnlyList<(string Definition, string InstanceId)> Pending);

/// <summary>Elsa's task manager for one caller; see TaskInfra.</summary>
public interface ITaskInfra
{
    /// <summary>The workflows whose running and completed instances the caller sees whoever works on them: null for every workflow (a
    /// configurator), the monitored ones for a monitor whose role may view tasks, none for anyone else.</summary>
    Task<IReadOnlyList<string>?> EveryonesDefinitionsAsync(ClaimsPrincipal user, IReadOnlyList<string> monitoredDefinitions, CancellationToken ct);
    /// <summary>The Elsa instance ids that have a task of this scope (Available or Pending: the caller's own, as the dashboard counts them), or for
    /// another scope any task, in <paramref name="status"/> when given.</summary>
    Task<IReadOnlyList<string>> InstanceIdsAsync(ClaimsPrincipal user, TaskListScope scope, UserTaskStatus? status, string? workflowDefinitionId, CancellationToken ct);
    /// <summary>For each of these instances (Elsa id, our status) the one of those tasks its row shows, by Elsa instance id.</summary>
    Task<IReadOnlyDictionary<string, UserTaskSummary>> CurrentTasksAsync(ClaimsPrincipal user, TaskListScope scope, UserTaskStatus? status, IReadOnlyDictionary<string, string> instances, CancellationToken ct);
    /// <summary>The instances I take part in through their tasks.</summary>
    Task<MyInstances> MyInstancesAsync(ClaimsPrincipal user, CancellationToken ct);
    Task<UserTaskDetail?> GetAsync(ClaimsPrincipal user, string taskId, CancellationToken ct);
    Task<UserTaskOperationResult> ClaimAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string operationId, CancellationToken ct);
    Task<UserTaskOperationResult> ReleaseAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string operationId, CancellationToken ct);
    Task<UserTaskOperationResult> AssignAsync(ClaimsPrincipal user, string taskId, int expectedRevision, string userId, string reason, string operationId, CancellationToken ct);
}
