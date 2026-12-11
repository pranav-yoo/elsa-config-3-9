using Elsa.Common;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.UserTasks.Services;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Filters;

namespace ILWorkFlow.Infrastructure.Workflows;

/// <summary>
/// Resumes the workflow with Elsa's own resumer, then closes the tasks that resume cancelled (the other branches of a parallel
/// fork, or the task just completed). Verified against Elsa 3.10.3: without this a cancelled task stays Assigned until Elsa's
/// reconciliation worker runs.
/// </summary>
public sealed class SiblingTaskFinalizer(DefaultUserTaskWorkflowResumer native, IUserTaskRepository tasks, IBookmarkStore bookmarks,
    IServiceProvider services, ISystemClock clock) : IUserTaskWorkflowResumer
{
    public async Task ResumeAsync(UserTask task, UserTaskStimulus stimulus, CancellationToken cancellationToken = default)
    {
        await native.ResumeAsync(task, stimulus, cancellationToken);

        var open = await tasks.QueryAsync(new UserTaskQuery
        {
            TenantId = task.TenantId, WorkflowInstanceId = task.WorkflowInstanceId, Limit = 100,
            Statuses = [UserTaskStatus.Assigned, UserTaskStatus.Available, UserTaskStatus.Unassigned, UserTaskStatus.Completing]
        }, cancellationToken);

        foreach (var other in open.Items)
        {
            var stillWaiting = await bookmarks.FindAsync(new BookmarkFilter { BookmarkId = other.BookmarkId, WorkflowInstanceId = other.WorkflowInstanceId }, cancellationToken);
            if (stillWaiting is null)
                await services.GetRequiredService<IUserTaskProjectionService>()
                    .FinalizeBookmarkRemovalAsync(new UserTaskBookmarkRemoval(other.TenantId, other.Id, other.BookmarkId, clock.UtcNow), cancellationToken);
        }
    }
}
