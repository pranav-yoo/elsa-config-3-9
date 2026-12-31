using Elsa.UserTasks.Models;
using ILWorkFlow.Contracts.Tasks.Requests;

namespace ILWorkFlow.UnitTests.Infrastructure;

/// <summary>TaskService maps our task statuses to Elsa's by name; this fails when an Elsa upgrade renames or adds one.</summary>
public class TaskEnumTests
{
    [Fact]
    public void Task_statuses_match_Elsa() => Assert.Equal(Enum.GetNames<UserTaskStatus>(), Enum.GetNames<TaskListStatus>());
}
