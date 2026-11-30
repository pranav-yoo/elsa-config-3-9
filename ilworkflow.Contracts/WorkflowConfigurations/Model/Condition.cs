using System.Text.Json;
using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>
/// One comparison against a ticket attribute, for example <c>amount GreaterThan 5000</c>.
/// In a rule, conditions without an <c>or_group</c> must all match; conditions sharing an <c>or_group</c> (1 or more)
/// match when any one of them does. A missing attribute or a value of another type never matches.
/// </summary>
/// <param name="Value">A string, number or boolean. Ordered operators need a number or a string (ISO dates compare correctly).</param>
public sealed record Condition(
    string Attribute,
    ConditionOperator Operator,
    JsonElement Value,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? OrGroup = null);

public enum ConditionOperator { Equals, NotEquals, GreaterThan, GreaterThanOrEqual, LessThan, LessThanOrEqual }
