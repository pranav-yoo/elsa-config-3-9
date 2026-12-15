using System.Globalization;
using System.Text.Json;
using FluentValidation;
namespace ILWorkFlow.Infrastructure.Workflows.Rules;

/// <summary>
/// A ticket's "attributes" object against the workflow's declared attributes: only declared keys, each of its type,
/// every required one present. Used on a workflow instance's submit (POST /api/v1/workflow-instances/save) and on RESUBMIT of a correction.
/// </summary>
public sealed class TicketAttributesValidator : AbstractValidator<JsonElement>
{
    public TicketAttributesValidator(AttributeDefinition[]? declared)
    {
        var fields = (declared ?? []).ToDictionary(field => field.Key);
        RuleFor(attributes => attributes).Custom((attributes, context) =>
        {
            if (attributes.ValueKind != JsonValueKind.Object)
            {
                context.AddFailure("attributes", "attributes must be an object.");
                return;
            }
            foreach (var value in attributes.EnumerateObject())
                if (!fields.TryGetValue(value.Name, out var field))
                    context.AddFailure(value.Name, $"Attribute '{value.Name}' is not declared for this workflow.");
                else if (value.Value.ValueKind != JsonValueKind.Null && !HasType(field, value.Value))
                    context.AddFailure(value.Name, $"'{value.Name}' must be {Describe(field)}.");
            foreach (var field in fields.Values.Where(field => field.Required))
                if (!attributes.TryGetProperty(field.Key, out var value) || value.ValueKind == JsonValueKind.Null)
                    context.AddFailure(field.Key, $"'{field.Key}' is required.");
        });
    }

    /// <summary>Whether <paramref name="value"/> is a valid value of <paramref name="field"/>. Also checks rule condition values.</summary>
    public static bool HasType(AttributeDefinition field, JsonElement value) => field.Type switch
    {
        AttributeType.String => value.ValueKind == JsonValueKind.String,
        AttributeType.Number => value.ValueKind == JsonValueKind.Number,
        AttributeType.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        AttributeType.Date => value.ValueKind == JsonValueKind.String
            && DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        AttributeType.Choice => value.ValueKind == JsonValueKind.String && (field.Choices ?? []).Contains(value.GetString()),
        _ => false
    };

    public static string Describe(AttributeDefinition field) => field.Type switch
    {
        AttributeType.String => "a string",
        AttributeType.Number => "a number",
        AttributeType.Boolean => "true or false",
        AttributeType.Date => "a date (yyyy-MM-dd)",
        _ => "one of: " + string.Join(", ", field.Choices ?? [])
    };
}
