using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>One approval step.</summary>
/// <param name="Key">Short unique ID, for example "A".</param>
/// <param name="Title">Shown as the task title.</param>
/// <param name="Assignment">Who receives the task.</param>
/// <param name="Actions">The buttons on the task. Each button says where the ticket goes next.</param>
/// <param name="Join">Only for the stage that parallel branches lead to: All waits for every branch, Any continues on the first.</param>
public sealed record StageDefinition(
    string Key,
    string Title,
    AssignmentDefinition Assignment,
    StageAction[]? Actions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JoinMode? Join = null);
