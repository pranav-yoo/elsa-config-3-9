using System.Text.Json;
namespace ILWorkFlow.Infrastructure.Workflows.Rules;

/// <summary>Evaluates rule conditions against a ticket's attributes (the JSON object the requester sent).</summary>
public static class RuleEvaluator
{
    /// <summary>
    /// Conditions without an or_group must all match; in each or_group (1 or more) at least one must match.
    /// No conditions never matches (validation rejects that).
    /// </summary>
    public static bool Matches(Condition[]? conditions, JsonElement attributes) =>
        conditions is { Length: > 0 }
        && conditions.Where(c => c.OrGroup is null or 0).All(c => Matches(c, attributes))
        && conditions.Where(c => c.OrGroup > 0).GroupBy(c => c.OrGroup).All(group => group.Any(c => Matches(c, attributes)));

    /// <summary>The route an action takes for these attributes: the first matching rule, else the action's own route.</summary>
    public static (IRoute Route, string Port) ChooseRoute(StageAction action, JsonElement attributes)
    {
        var rules = action.Rules ?? [];
        for (var i = 0; i < rules.Length; i++)
            if (Matches(rules[i].Conditions, attributes))
                return (rules[i], StageAction.RulePort(action.ActionKey, i));
        return (action, action.ActionKey);
    }

    private static bool Matches(Condition condition, JsonElement attributes)
    {
        if (attributes.ValueKind != JsonValueKind.Object || !attributes.TryGetProperty(condition.Attribute, out var value)) return false;

        int comparison;
        switch (value.ValueKind, condition.Value.ValueKind)
        {
            case (JsonValueKind.Number, JsonValueKind.Number):
                comparison = value.GetDecimal().CompareTo(condition.Value.GetDecimal());
                break;
            case (JsonValueKind.String, JsonValueKind.String):
                comparison = string.CompareOrdinal(value.GetString(), condition.Value.GetString());
                break;
            case (JsonValueKind.True or JsonValueKind.False, JsonValueKind.True or JsonValueKind.False):
                // Booleans have no order: only Equals and NotEquals apply.
                var same = value.GetBoolean() == condition.Value.GetBoolean();
                return condition.Operator switch
                {
                    ConditionOperator.Equals => same,
                    ConditionOperator.NotEquals => !same,
                    _ => false
                };
            default:
                return false; // missing value or different types
        }

        return condition.Operator switch
        {
            ConditionOperator.Equals => comparison == 0,
            ConditionOperator.NotEquals => comparison != 0,
            ConditionOperator.GreaterThan => comparison > 0,
            ConditionOperator.GreaterThanOrEqual => comparison >= 0,
            ConditionOperator.LessThan => comparison < 0,
            ConditionOperator.LessThanOrEqual => comparison <= 0,
            _ => false
        };
    }
}
