using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Workflows;

namespace ILWorkFlow.UnitTests.Infrastructure;

public class UnfinishedTasksTests
{
    /// <summary>A status Elsa adds later must be sorted into one of the two, or its repair pass would never see those tasks.</summary>
    [Fact]
    public void EveryStatusIsUnfinishedOrFinished()
    {
        UserTaskStatus[] finished = [UserTaskStatus.Completed, UserTaskStatus.TimedOut, UserTaskStatus.Cancelled];
        Assert.Equal(Enum.GetValues<UserTaskStatus>().Except(finished).Order(), UnfinishedTasks.Statuses.Order());
    }
}
