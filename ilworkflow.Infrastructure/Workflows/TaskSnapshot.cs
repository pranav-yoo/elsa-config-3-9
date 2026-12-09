using System.Text.Json.Serialization;
using Elsa.UserTasks.Activities;
using Elsa.UserTasks.Models;

namespace IlWorkflow.Infrastructure.Workflows;

/// <summary>
/// Everything a ticket task needs from its creation to its completion, written once when the task is created:
/// the setup version it runs, its stage, whether it is a correction, who it was given to, and display names
/// (of users and of groups, keyed by id).
/// <see cref="TicketReview"/> builds the Elsa task from it, <see cref="TicketFormProvider"/> validates the decision with it
/// (it is the task form's binding), and <see cref="ParallelReview"/> routes a branch with it.
/// </summary>
public sealed record TaskSnapshot(
    WorkflowSetup Setup,
    string StageKey,
    bool Correction,
    ResolvedAssignment Assignment,
    Dictionary<string, string?> Names)
{
    /// <summary>The task's stage; null only for a task saved by an older build, whose snapshot has another shape.</summary>
    [JsonIgnore] public StageDefinition? Stage => Setup?.FindStage(StageKey ?? "");

    [JsonIgnore] public string TaskType => Correction ? TicketReview.CorrectionTaskType : TicketReview.StageTaskType(StageKey);

    [JsonIgnore] public string Title => Correction ? "Correct and resubmit: " + Stage!.StageTitle : Stage!.StageTitle;

    [JsonIgnore]
    public string Summary => Assignment.Blocked ? "Assignment blocked. Supervisor reassignment required." : Stage!.StageDescription ?? "Review this request.";

    [JsonIgnore]
    public UserTaskActionDefinition[] Buttons => Correction
        ? [new(TaskActionKeys.Resubmit, "Resubmit")]
        : Stage!.Actions!.Select(action => new UserTaskActionDefinition(action.ActionKey, action.DisplayLabel)).ToArray();

    /// <summary>The task's tags: "monitor:&lt;group&gt;" for each of the workflow's monitor groups (read by TaskAccessPolicy).</summary>
    [JsonIgnore]
    public string[] Tags =>
    [
        .. (Setup.MonitorGroups ?? []).Select(group => TaskSnapshotTags.Monitor + group)
    ];

    /// <summary>A user with the display name looked up when the task was created.</summary>
    public ParticipantReference Person(string id) => TicketState.User(id, Names.GetValueOrDefault(id));

    /// <summary>A group with the display name looked up when the task was created.</summary>
    public ParticipantReference Group(string id) => TicketState.Group(id, Names.GetValueOrDefault(id));

    /// <summary>The action configured for a pressed key, matched ignoring case.</summary>
    public StageAction Action(string actionKey) =>
        Stage!.Actions!.First(action => string.Equals(action.ActionKey, actionKey, StringComparison.OrdinalIgnoreCase));

    public string Write() => ConfigurationJson.Write(this);

    public static TaskSnapshot Read(string json) => ConfigurationJson.Read<TaskSnapshot>(json);
}

/// <summary>The tag prefix that marks a task's monitor groups (read by TaskAccessPolicy).</summary>
public static class TaskSnapshotTags
{
    public const string Monitor = "monitor:";
}
