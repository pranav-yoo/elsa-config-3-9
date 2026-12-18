using System.Text.Json.Serialization;

namespace ILWorkFlow.Contracts.WorkflowConfigurations.Model;

/// <summary>
/// One ticket attribute the workflow routes on, taken from the attribute configuration (its applicable_in_workflow
/// attributes) when the workflow configuration is saved. A ticket may only send these to Elsa, each of its type; rule
/// conditions may only test them.
/// </summary>
/// <param name="Key">The attribute_key, for example "claimAmount".</param>
/// <param name="Type">String, Number, Boolean or Date (text "yyyy-MM-dd"), from the attribute's data_type.</param>
/// <param name="Required">The attribute's is_mandatory: a submitted ticket must carry a value.</param>
public sealed record AttributeDefinition(
    string Key,
    AttributeType Type,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Required = false);

public enum AttributeType { String, Number, Boolean, Date }
