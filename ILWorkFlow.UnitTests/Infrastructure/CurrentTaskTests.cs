using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Persistence.Entities;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;
using ILWorkFlow.Infrastructure.Workflows.Rules;

namespace ILWorkFlow.UnitTests.Infrastructure;

public sealed class CurrentTaskTests
{
    private static TaskKey Task(string id, UserTaskStatus status, int minute, string? assignee = null) =>
        new(id, "instance", status, assignee, new DateTimeOffset(2026, 1, 1, 0, minute, 0, TimeSpan.Zero));

    private static string Of(string instanceStatus, params TaskKey[] tasks) => CurrentTask.Of(tasks, instanceStatus, "me").Id;

    [Fact]
    public void Open_ShowsTheOpenTask_NotALaterCompletedStage() =>
        Assert.Equal("open", Of(InstanceStatus.Open, Task("done", UserTaskStatus.Completed, 9), Task("open", UserTaskStatus.Assigned, 1, "other")));

    [Fact]
    public void Open_ParallelStages_ShowsMyOwnFirst_ThenTheNewest()
    {
        Assert.Equal("mine", Of(InstanceStatus.Open, Task("theirs", UserTaskStatus.Assigned, 9, "other"), Task("mine", UserTaskStatus.Assigned, 1, "me")));
        Assert.Equal("newer", Of(InstanceStatus.Open, Task("older", UserTaskStatus.Available, 1), Task("newer", UserTaskStatus.Available, 2)));
    }

    [Fact]
    public void Ended_ShowsTheTaskThatEndedLikeTheInstance()
    {
        TaskKey[] tasks = [Task("first", UserTaskStatus.Completed, 1), Task("last", UserTaskStatus.Completed, 2), Task("sibling", UserTaskStatus.Cancelled, 3)];
        Assert.Equal("last", Of(InstanceStatus.Completed, tasks));
        Assert.Equal("sibling", Of(InstanceStatus.Cancelled, tasks));
    }
}
