using System.Text.Json.Serialization;

namespace ILWorkFlow.Contracts.WorkflowConfigurations.Model;

/// <summary>
/// Where a ticket goes: <c>kind</c> plus the target stage keys.
/// <list type="bullet">
/// <item><c>Stage</c> + one stage key: open that stage. Two or more stage keys open them in parallel (a fork).</item>
/// <item><c>Correction</c> + one stage key: send the ticket back to the requester; after RESUBMIT it goes to that stage.</item>
/// <item><c>End</c>, no stage keys: finish the ticket. Other open parallel tasks are cancelled.</item>
/// </list>
/// </summary>
public interface IRoute
{
    DestinationKind Kind { get; }
    string[]? StageKeys { get; }
}

public enum DestinationKind { Stage, Correction, End }

/// <summary>One button on a task, for example APPROVE, REJECT or REFER_UW.</summary>
/// <param name="ActionKey">UPPER_CASE key sent by the client when the button is pressed.</param>
/// <param name="ActionLabel">Button text. Defaults to the key.</param>
/// <param name="Kind">Where the ticket goes (see <see cref="IRoute"/>) when no rule matches.</param>
/// <param name="StageKeys">Target stages for Stage and Correction.</param>
/// <param name="RequireReason">When true the user must send a non-empty "reason".</param>
/// <param name="Rules">Optional. Checked in order against the ticket attributes; the first match decides where the ticket goes.</param>
public sealed record StageAction(
    string ActionKey,
    string? ActionLabel,
    DestinationKind Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? StageKeys = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RequireReason = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RouteRule[]? Rules = null) : IRoute
{
    [JsonIgnore] public string DisplayLabel => string.IsNullOrWhiteSpace(ActionLabel) ? ActionKey : ActionLabel;

    /// <summary>The default route first, then each rule, each with the flowchart port it leaves through.</summary>
    [JsonIgnore]
    public IEnumerable<(IRoute Route, string Port)> Routes =>
        new[] { ((IRoute)this, ActionKey) }.Concat((Rules ?? []).Select((rule, i) => ((IRoute)rule, RulePort(ActionKey, i))));

    /// <summary>Port of rule <paramref name="index"/>; ':' cannot appear in an action key, so it never clashes with another button.</summary>
    public static string RulePort(string actionKey, int index) => $"{actionKey}:rule{index + 1}";
}

/// <summary>When every condition matches, the ticket goes to this route instead of the action's default one.</summary>
public sealed record RouteRule(
    Condition[] Conditions,
    DestinationKind Kind,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? StageKeys = null) : IRoute;

public static class RouteExtensions
{
    /// <summary>Two or more stages: the route opens them in parallel.</summary>
    public static bool IsFork(this IRoute route) => route.Kind == DestinationKind.Stage && route.StageKeys is { Length: > 1 };

    /// <summary>The single target stage of a Stage or Correction route.</summary>
    public static string? Target(this IRoute route) => route.StageKeys is { Length: 1 } keys ? keys[0] : null;
}

/// <summary>
/// RESUBMIT is the only button on a correction task and is reserved.
/// Every other stage is free to define its own action keys (for example APPROVE, REJECT or REFER_UW).
/// </summary>
public static class TaskActionKeys
{
    public const string Resubmit = "RESUBMIT";
}
