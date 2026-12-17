using Elsa.UserTasks.Models;
using ILWorkFlow.Contracts.Tasks.Requests;

namespace ILWorkFlow.UnitTests.Infrastructure;

/// <summary>TaskService maps our task enums to Elsa's by name; these fail when an Elsa upgrade renames or adds one.</summary>
public class TaskEnumTests
{
    [Fact]
    public void Task_statuses_match_Elsa() => Assert.Equal(Enum.GetNames<UserTaskStatus>(), Enum.GetNames<TaskListStatus>());

    [Fact]
    public void Task_list_scopes_are_Elsa_scopes() =>
        Assert.All(Enum.GetNames<TaskListScope>(), name => Assert.True(Enum.IsDefined(typeof(UserTaskQueryScopeKind), name), name));
}
