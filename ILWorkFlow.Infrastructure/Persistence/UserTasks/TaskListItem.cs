using Elsa.UserTasks.Models;
using ILWorkFlow.Contracts.Tasks.Requests;

namespace ILWorkFlow.Infrastructure.Persistence.UserTasks;

/// <summary>One workflow instance: its number, dashboard attributes (in layout order) and the task that matters now as Elsa gives it
/// (id is empty when Elsa has no task for it).</summary>
public sealed record TaskListItem : UserTaskSummary
{
    public TaskListItem(UserTaskSummary task) : base(task) { }

    public string? InstanceNumber { get; init; }

    public IReadOnlyList<TaskAttribute> Attributes { get; init; } = [];
}
