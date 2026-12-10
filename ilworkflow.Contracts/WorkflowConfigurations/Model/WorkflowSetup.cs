using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>
/// A complete approval workflow: the first stage, every stage and the ticket attributes it accepts.
/// This object is stored as JSON and also embedded in the generated Elsa definition,
/// so a running ticket always uses the version it was started with.
/// </summary>
/// <param name="MonitorGroups">Member group ids who monitor this workflow: they read its tickets and tasks, and their role
/// decides what else (a role with user-tasks:assign may also assign, release and cancel its tasks).</param>
/// <param name="RequesterGroups">When given, only members of these groups may raise tickets for this workflow; omitted =
/// anyone whose role may submit tickets.</param>
/// <param name="Attributes">The ticket attributes this workflow accepts. None declared: tickets carry no attributes.</param>
/// <param name="AttrConfigVersionId">The one attribute_configuration version (of the same workflow definition) this workflow
/// version uses. Saving fails unless every declared attribute is applicable_in_workflow in it; workflow instances store their
/// data against it.</param>
public sealed record WorkflowSetup(
    string StartStage,
    StageDefinition[] Stages,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? MonitorGroups = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? RequesterGroups = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AttributeDefinition[]? Attributes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AttrConfigVersionId = null)
{
    public StageDefinition? FindStage(string key) => Stages.FirstOrDefault(stage => stage.StageKey == key);
}

/// <summary>One approval step.</summary>
/// <param name="StageKey">Short unique ID, for example "A".</param>
/// <param name="StageTitle">Shown as the task title.</param>
/// <param name="StageDescription">Optional. Shown as the task summary.</param>
/// <param name="Assignment">Who receives the task.</param>
/// <param name="Actions">The buttons on the task. Each button says where the ticket goes next.</param>
/// <param name="Join">Only for the stage that parallel branches lead to: All waits for every branch, Any continues on the first.</param>
public sealed record StageDefinition(
    string StageKey,
    string StageTitle,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StageDescription,
    AssignmentDefinition Assignment,
    StageAction[]? Actions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JoinMode? Join = null);

/// <summary>How a stage that several parallel branches lead to is opened: after every branch (All) or after the first one (Any).</summary>
public enum JoinMode { All, Any }
