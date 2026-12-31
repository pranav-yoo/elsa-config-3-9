using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;

namespace ILWorkFlow.Infrastructure.Workflows.Rules;

/// <summary>Which of an instance's tasks its one row in the task list shows.</summary>
public static class CurrentTask
{
    /// <summary>The task that matches how the instance stands: completed or cancelled like it, or while it is open an open one, the
    /// caller's own first. Of several (parallel stages) the newest; the id breaks a tie.</summary>
    public static TaskKey Of(IEnumerable<TaskKey> tasks, string instanceStatus, string callerId) =>
        tasks.OrderBy(x => instanceStatus switch
        {
            InstanceStatus.Completed => x.Status == UserTaskStatus.Completed ? 0 : 1,
            InstanceStatus.Cancelled => x.Status == UserTaskStatus.Cancelled ? 0 : 1,
            _ => x.Status is UserTaskStatus.Completed or UserTaskStatus.Cancelled or UserTaskStatus.TimedOut ? 2 : x.AssigneeId == callerId ? 0 : 1,
        }).ThenByDescending(x => x.At).ThenByDescending(x => x.Id, StringComparer.Ordinal).First();
}
