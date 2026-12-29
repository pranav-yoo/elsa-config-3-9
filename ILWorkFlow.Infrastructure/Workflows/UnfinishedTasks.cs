using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;

namespace ILWorkFlow.Infrastructure.Workflows;

/// <summary>
/// The task repository as Elsa's reconciler sees it: without the finished tasks. Every 15 minutes, and at startup, Elsa (3.10.3) loads
/// every task there ever was and looks up each one's bookmark, then does nothing for a finished one, so the pass grows for ever. It also
/// loads the whole task of every bookmark (7 queries) only to see that it exists; here one query reads the keys of all of them.
/// Everything else goes to Elsa's own repository. One instance per pass: the keys are read once.
/// </summary>
public sealed class UnfinishedTasks(IUserTaskRepository tasks, ElsaTaskQuery elsaQuery) : IUserTaskRepository
{
    /// <summary>What the reconciler gets for a task that exists: it only checks for null.</summary>
    private static readonly UserTask Exists = new();
    private IReadOnlySet<string>? keys;

    public static readonly UserTaskStatus[] Statuses = [UserTaskStatus.Unassigned, UserTaskStatus.Available, UserTaskStatus.Assigned,
        UserTaskStatus.Completing, UserTaskStatus.TimingOut, UserTaskStatus.Cancelling];

    public Task<UserTaskQueryResult> QueryAsync(UserTaskQuery query, CancellationToken cancellationToken = default) =>
        tasks.QueryAsync(query with { Statuses = Statuses }, cancellationToken);

    public Task<UserTask?> GetAsync(string tenantId, string taskId, CancellationToken cancellationToken = default) => tasks.GetAsync(tenantId, taskId, cancellationToken);
    /// <summary>A key that is not among the unfinished tasks (finished or created since, or really missing) is looked up as Elsa does.</summary>
    public async Task<UserTask?> FindByMaterializationKeyAsync(string tenantId, string key, CancellationToken cancellationToken = default)
    {
        keys ??= await elsaQuery.MaterializationKeysAsync(new UserTaskQuery { TenantId = tenantId, Statuses = Statuses }, cancellationToken);
        return keys.Contains(key) ? Exists : await tasks.FindByMaterializationKeyAsync(tenantId, key, cancellationToken);
    }

    public Task<UserTask?> FindByBookmarkIdAsync(string tenantId, string bookmarkId, CancellationToken cancellationToken = default) =>
        tasks.FindByBookmarkIdAsync(tenantId, bookmarkId, cancellationToken);
    public Task<(UserTask Task, UserTaskInvitation Invitation)?> FindByInvitationTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        tasks.FindByInvitationTokenHashAsync(tokenHash, cancellationToken);
    public Task SaveAsync(UserTask task, int expectedRevision, CancellationToken cancellationToken = default) => tasks.SaveAsync(task, expectedRevision, cancellationToken);
    public Task AddProjectionAsync(UserTask task, CancellationToken cancellationToken = default) => tasks.AddProjectionAsync(task, cancellationToken);
    public Task AppendEventAsync(string tenantId, string taskId, UserTaskEvent @event, CancellationToken cancellationToken = default) =>
        tasks.AppendEventAsync(tenantId, taskId, @event, cancellationToken);
    public Task<bool> TryMutateAsync(string tenantId, string taskId, int expectedRevision, Func<UserTask, bool> mutation, CancellationToken cancellationToken = default) =>
        tasks.TryMutateAsync(tenantId, taskId, expectedRevision, mutation, cancellationToken);
}
