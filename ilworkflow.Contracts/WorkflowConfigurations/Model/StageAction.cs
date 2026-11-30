using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>One button on a task, for example APPROVE, REJECT or REFER_UW.</summary>
/// <param name="Key">UPPER_CASE key sent by the client when the button is pressed.</param>
/// <param name="Label">Button text. Defaults to the key.</param>
/// <param name="Destinations">Where the ticket goes when this button is pressed. Two or more stages open in parallel.</param>
/// <param name="RequireReason">When true the user must send a non-empty "reason".</param>
/// <param name="DeniedMembers">User IDs who may not press this button. Leave empty for everyone.</param>
public sealed record StageAction(
    string Key,
    string? Label,
    Destination[] Destinations,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RequireReason = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? DeniedMembers = null)
{
    [JsonIgnore] public string DisplayLabel => string.IsNullOrWhiteSpace(Label) ? Key : Label;

    /// <summary>Two or more destinations: the button opens those stages in parallel (a fork).</summary>
    [JsonIgnore] public bool IsFork => Destinations is { Length: > 1 };
}

/// <summary>
/// Where a ticket goes after a button is pressed.
/// <list type="bullet">
/// <item><c>Stage</c> + StageKey: open that stage's task.</item>
/// <item><c>Correction</c> + StageKey: send the ticket back to the requester; after RESUBMIT it goes to StageKey.</item>
/// <item><c>End</c>: finish the ticket. Other open parallel tasks are cancelled.</item>
/// </list>
/// </summary>
public sealed record Destination(DestinationKind Kind, string? StageKey = null);

public enum DestinationKind { Stage, Correction, End }

/// <summary>
/// RESUBMIT is the only button on a correction task and is reserved.
/// Every other stage is free to define its own action keys (for example APPROVE, REJECT or REFER_UW).
/// </summary>
public static class TaskActionKeys
{
    public const string Resubmit = "RESUBMIT";
}
