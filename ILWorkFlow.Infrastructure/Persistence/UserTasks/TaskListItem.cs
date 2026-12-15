using Elsa.UserTasks.Models;
using ILWorkFlow.Contracts.Tasks.Requests;

namespace ILWorkFlow.Infrastructure.Persistence.UserTasks;

/// <summary>A task as Elsa lists it, plus its workflow instance's number and dashboard attributes (in layout order).</summary>
public sealed record TaskListItem : UserTaskSummary
{
    public TaskListItem(UserTaskSummary task) : base(task) { }

    public string? InstanceNumber { get; init; }

    public IReadOnlyList<TaskAttribute> Attributes { get; init; } = [];
}

/// <summary>A page of the task list: Elsa's shape (items, next_cursor, total_count).</summary>
public sealed record TaskListPage(IReadOnlyList<TaskListItem> Items, string? NextCursor, int? TotalCount);
