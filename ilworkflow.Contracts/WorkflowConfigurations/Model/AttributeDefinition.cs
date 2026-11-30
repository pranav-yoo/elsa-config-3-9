using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>
/// One ticket attribute the workflow accepts. A ticket (and a resubmitted correction) may only carry declared attributes,
/// each of its type; rule conditions may only test declared attributes.
/// </summary>
/// <param name="Key">The name used in the ticket's "attributes" object and in rule conditions, for example "claimAmount".</param>
/// <param name="Type">String, Number, Boolean, Date (text "yyyy-MM-dd") or Choice (one of <paramref name="Choices"/>).</param>
/// <param name="Required">The ticket must carry a non-null value.</param>
/// <param name="Choices">The allowed values of a Choice attribute.</param>
public sealed record AttributeDefinition(
    string Key,
    AttributeType Type,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Required = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Choices = null);

public enum AttributeType { String, Number, Boolean, Date, Choice }
