using Elsa.Common;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.UserTasks.Services;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Filters;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;

namespace ILWorkFlow.Infrastructure.Workflows;

/// <summary>
/// Resumes the workflow with Elsa's own resumer, then closes the tasks that resume cancelled (the other branches of a parallel
/// fork, or the task just completed). Verified against Elsa 3.10.3: without this a cancelled task stays Assigned until Elsa's
/// reconciliation worker runs. Cancelling a whole run leaves its tasks open too (and its bookmarks in place), so cancel
/// calls <see cref="CloseTasksNoLongerAwaitedAsync"/> with <c>runEnded</c>.
/// </summary>
public sealed class SiblingTaskFinalizer(DefaultUserTaskWorkflowResumer native, ElsaTaskQuery tasks, IBookmarkStore bookmarks,
    IServiceProvider services, ISystemClock clock) : IUserTaskWorkflowResumer
{
    public async Task ResumeAsync(UserTask task, UserTaskStimulus stimulus, CancellationToken cancellationToken = default)
    {
        await native.ResumeAsync(task, stimulus, cancellationToken);
        await CloseTasksNoLongerAwaitedAsync(task.TenantId, task.WorkflowInstanceId, cancellationToken);
    }

    /// <summary>Closes the run's open tasks whose bookmark is gone (the workflow no longer waits for them), or every open task
    /// when <paramref name="runEnded"/> (a cancelled run waits for nothing).</summary>
    public async Task CloseTasksNoLongerAwaitedAsync(string tenantId, string workflowInstanceId, CancellationToken cancellationToken, bool runEnded = false)
    {
        var open = await tasks.OpenTasksAsync(new UserTaskQuery
        {
            TenantId = tenantId, WorkflowInstanceId = workflowInstanceId,
            Statuses = [UserTaskStatus.Assigned, UserTaskStatus.Available, UserTaskStatus.Unassigned, UserTaskStatus.Completing]
        }, cancellationToken);

        foreach (var other in open)
        {
            var stillWaiting = runEnded ? null : await bookmarks.FindAsync(new BookmarkFilter { BookmarkId = other.BookmarkId, WorkflowInstanceId = workflowInstanceId }, cancellationToken);
            if (stillWaiting is null)
                await services.GetRequiredService<IUserTaskProjectionService>()
                    .FinalizeBookmarkRemovalAsync(new UserTaskBookmarkRemoval(tenantId, other.Id, other.BookmarkId, clock.UtcNow), cancellationToken);
        }
    }
}
