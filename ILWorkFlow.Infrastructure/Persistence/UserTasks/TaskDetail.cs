using System.Text.Json;
using Elsa.UserTasks.Models;

namespace ILWorkFlow.Infrastructure.Persistence.UserTasks;

/// <summary>A task as Elsa gives it, whose <see cref="Actions"/> also say whether they need a remark. Elsa's own detail is sealed
/// and its buttons have only a key and a label, so its fields are repeated here.</summary>
public sealed record TaskDetail : UserTaskSummary
{
    public TaskDetail(UserTaskDetail task) : base(task)
    {
        (Instructions, Data, Disclosure, Workflow, Form) = (task.Instructions, task.Data, task.Disclosure, task.Workflow, task.Form);
        (Outcome, Response, CompletedBy) = (task.Outcome, task.Response, task.CompletedBy);
    }

    public string? Instructions { get; }
    public JsonElement? Data { get; }
    public UserTaskDisclosure Disclosure { get; }
    public UserTaskWorkflowContext? Workflow { get; }
    public UserTaskFormProjection? Form { get; }
    public IReadOnlyList<TaskButton> Actions { get; init; } = [];
    public string? Outcome { get; }
    public JsonElement? Response { get; }
    public UserTaskParticipantSummary? CompletedBy { get; }
}

/// <summary>A button of the task's stage.</summary>
/// <param name="RequireRemark">The actions API refuses this button without a remark (the configuration's require_reason).</param>
public sealed record TaskButton(string Key, string Label, bool RequireRemark);
