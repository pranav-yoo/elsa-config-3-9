using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>
/// A complete approval workflow: the first stage, every stage and the ticket attributes it accepts.
/// This object is stored as JSON and also embedded in the generated Elsa definition,
/// so a running ticket always uses the version it was started with.
/// </summary>
/// <param name="SupervisorGroups">Member group ids that may read, assign, release and cancel every task of this workflow.</param>
/// <param name="ObserverGroups">Member group ids that may read every task and ticket of this workflow.</param>
/// <param name="Attributes">The ticket attributes this workflow accepts. None declared: tickets carry no attributes.</param>
/// <param name="AttributeVersionId">The attribute configuration version (from the attribute configuration API) this workflow uses,
/// so every dependent attribute is read from that one version. Optional for now.</param>
public sealed record WorkflowSetup(
    string StartStage,
    StageDefinition[] Stages,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? SupervisorGroups = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? ObserverGroups = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AttributeDefinition[]? Attributes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AttributeVersionId = null)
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
/// <param name="ObserverGroups">Member group ids that may read this stage's tasks.</param>
public sealed record StageDefinition(
    string StageKey,
    string StageTitle,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StageDescription,
    AssignmentDefinition Assignment,
    StageAction[]? Actions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JoinMode? Join = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? ObserverGroups = null);

/// <summary>How a stage that several parallel branches lead to is opened: after every branch (All) or after the first one (Any).</summary>
public enum JoinMode { All, Any }
