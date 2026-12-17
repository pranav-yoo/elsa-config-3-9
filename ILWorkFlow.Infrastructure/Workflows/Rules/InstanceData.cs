using System.Text.Json;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Contracts.Tasks.Requests;
using ILWorkFlow.Contracts.WorkflowInstances;
namespace ILWorkFlow.Infrastructure.Workflows.Rules;

/// <summary>Reads a workflow instance's section data against its attribute configuration. Keys are unique across the
/// whole configuration, so the sections are only layout: every check works on attribute_key alone.</summary>
public static class InstanceData
{
    /// <summary>Every attribute value by key, in the order sent. A key sent twice is a 400.</summary>
    public static Dictionary<string, JsonElement> Values(IReadOnlyList<InstanceSection>? data)
    {
        var values = new Dictionary<string, JsonElement>();
        foreach (var attribute in (data ?? []).SelectMany(section =>
                     (section.Attributes ?? []).Concat((section.SubSection ?? []).SelectMany(sub => sub.Attributes ?? []))))
        {
            if (string.IsNullOrWhiteSpace(attribute.AttributeKey)) throw Errors.Validation("Every attribute needs an attribute_key.");
            if (!values.TryAdd(attribute.AttributeKey, attribute.AttributeValue ?? default))
                throw Errors.Validation($"Attribute '{attribute.AttributeKey}' is sent more than once.");
        }
        return values;
    }

    /// <summary>The configuration's attributes in form order. A configuration that repeats a key cannot store data (409).</summary>
    public static IReadOnlyList<AttributeConfigurationAttribute> Attributes(AttributeConfigurationPayload configuration)
    {
        var attributes = configuration.Section.SelectMany(section =>
            section.Attributes.Concat((section.SubSection ?? []).SelectMany(sub => sub.Attributes))).ToList();
        var repeated = attributes.GroupBy(a => a.AttributeKey).FirstOrDefault(group => group.Count() > 1);
        return repeated is null ? attributes
            : throw new DomainException(ErrorCode.Conflict, $"The attribute configuration repeats the key '{repeated.Key}'; fix it before saving data.");
    }

    /// <summary>
    /// Where the data does not follow its configuration's layout: a section or sub-section code the configuration does not
    /// have, or an attribute that is not in the section (or sub-section) it was sent in. Empty when the layout matches.
    /// One pass over the data with hash lookups: microseconds, next to the database round trips of the same save.
    /// </summary>
    public static IReadOnlyList<string> LayoutErrors(AttributeConfigurationPayload configuration, IReadOnlyList<InstanceSection>? data)
    {
        var layout = configuration.Section.ToDictionary(section => section.SectionCode ?? "", section => (
            Keys: section.Attributes.Select(a => a.AttributeKey).ToHashSet(),
            Subs: (section.SubSection ?? []).ToDictionary(sub => sub.SubSectionCode ?? "", sub => sub.Attributes.Select(a => a.AttributeKey).ToHashSet())));
        var errors = new List<string>();
        foreach (var section in data ?? [])
        {
            var code = section.SectionCode ?? "";
            if (!layout.TryGetValue(code, out var expected))
            {
                errors.Add($"Section '{code}' is not in the attribute configuration.");
                continue;
            }
            errors.AddRange((section.Attributes ?? []).Where(a => !expected.Keys.Contains(a.AttributeKey))
                .Select(a => $"Attribute '{a.AttributeKey}' is not in section '{code}'."));
            foreach (var sub in section.SubSection ?? [])
            {
                var subCode = sub.SubSectionCode ?? "";
                if (!expected.Subs.TryGetValue(subCode, out var subKeys)) errors.Add($"Sub-section '{subCode}' is not in section '{code}'.");
                else errors.AddRange((sub.Attributes ?? []).Where(a => !subKeys.Contains(a.AttributeKey))
                    .Select(a => $"Attribute '{a.AttributeKey}' is not in sub-section '{subCode}' of section '{code}'."));
            }
        }
        return errors;
    }

    /// <summary>The mandatory attributes with no value (absent, null or blank), in form order.</summary>
    public static IReadOnlyList<string> MissingMandatory(IEnumerable<AttributeConfigurationAttribute> attributes, IReadOnlyDictionary<string, JsonElement> values) =>
        attributes.Where(a => a.IsMandatory == true && !(values.TryGetValue(a.AttributeKey!, out var value) && IsFilled(value)))
            .Select(a => a.AttributeKey!).ToList();

    /// <summary>One row of il_workflow.instance_search_index per searchable attribute that has a value. Text always holds the
    /// value as written; the typed column for its data_type is set only when the value parses as that type.</summary>
    public static IReadOnlyList<SearchValue> SearchValues(IEnumerable<AttributeConfigurationAttribute> attributes, IReadOnlyDictionary<string, JsonElement> values) =>
        attributes.Where(a => a.IsSearchable == true && values.TryGetValue(a.AttributeKey!, out var value) && IsFilled(value))
            .Select(a => Typed(a.AttributeKey!, a.DataType, values[a.AttributeKey!])).ToList();

    /// <summary>The search operators a searchable attribute supports: numbers and moments get a typed column (see
    /// <see cref="Typed"/>), so they compare by range; anything else is text, matched exactly or by part.</summary>
    public static IReadOnlyList<SearchOperator> Operators(string? dataType) => dataType?.ToLowerInvariant() switch
    {
        "decimal" or "number" or "numeric" or "integer" or "int" or "currency" or "date" or "datetime" or "time" =>
            [SearchOperator.Eq, SearchOperator.Gt, SearchOperator.Gte, SearchOperator.Lt, SearchOperator.Lte],
        _ => [SearchOperator.Eq, SearchOperator.Contains],
    };

    private static SearchValue Typed(string key, string? dataType, JsonElement value)
    {
        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        var row = new SearchValue(key, text);
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        return dataType?.ToLowerInvariant() switch
        {
            "decimal" or "number" or "numeric" or "integer" or "int" or "currency" => value.ValueKind == JsonValueKind.Number
                ? row with { Number = value.GetDecimal() }
                : decimal.TryParse(text, System.Globalization.NumberStyles.Number, invariant, out var number) ? row with { Number = number } : row,
            "date" => DateOnly.TryParseExact(text, "yyyy-MM-dd", invariant, System.Globalization.DateTimeStyles.None, out var date) ? row with { Date = date } : row,
            "datetime" => DateTimeOffset.TryParse(text, invariant, System.Globalization.DateTimeStyles.AssumeUniversal, out var at) ? row with { DateTime = at } : row,
            "time" => TimeOnly.TryParse(text, invariant, out var time) ? row with { Time = time } : row,
            _ => row
        };
    }

    /// <summary>
    /// The attributes the Elsa instance routes on: the workflow's declared attributes that have a value. A Number or Boolean
    /// written as text is converted when it parses; otherwise it is passed on as sent and Elsa's validation rejects it.
    /// </summary>
    public static Dictionary<string, JsonElement> ForElsa(AttributeDefinition[]? declared, IReadOnlyDictionary<string, JsonElement> values)
    {
        var sent = new Dictionary<string, JsonElement>();
        foreach (var field in declared ?? [])
        {
            if (!values.TryGetValue(field.Key, out var value) || !IsFilled(value)) continue;
            var text = value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : null;
            sent[field.Key] = field.Type switch
            {
                AttributeType.Number when decimal.TryParse(text, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out var number) => JsonSerializer.SerializeToElement(number),
                AttributeType.Boolean when bool.TryParse(text, out var flag) => JsonSerializer.SerializeToElement(flag),
                _ => value
            };
        }
        return sent;
    }

    /// <summary>The declared workflow attributes that the attribute configuration does not mark applicable_in_workflow
    /// (switched off, unset, or missing). Saving a workflow configuration fails while any are left.</summary>
    public static IReadOnlyList<string> NotApplicableInWorkflow(AttributeDefinition[]? declared, IEnumerable<AttributeConfigurationAttribute> attributes)
    {
        var applicable = attributes.Where(a => a.ApplicableInWorkflow == true).Select(a => a.AttributeKey).ToHashSet();
        return (declared ?? []).Select(field => field.Key).Where(key => !applicable.Contains(key)).ToList();
    }

    /// <summary>A search value as the first moment it parses as: a date (yyyy-MM-dd), else a date-time (UTC), else a time.</summary>
    public static (DateOnly? Date, DateTimeOffset? DateTime, TimeOnly? Time) ParseMoment(string text)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        if (DateOnly.TryParseExact(text, "yyyy-MM-dd", invariant, System.Globalization.DateTimeStyles.None, out var date)) return (date, null, null);
        if (DateTimeOffset.TryParse(text, invariant, System.Globalization.DateTimeStyles.AssumeUniversal, out var at)) return (null, at.ToUniversalTime(), null);
        return TimeOnly.TryParse(text, invariant, out var time) ? (null, null, time) : (null, null, null);
    }

    public static bool IsFilled(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => false,
        JsonValueKind.String => !string.IsNullOrWhiteSpace(value.GetString()),
        _ => true
    };
}

/// <summary>A searchable attribute's value: as text, plus the one typed column its data_type parses into (if any).</summary>
public sealed record SearchValue(string Key, string Text, decimal? Number = null, DateTimeOffset? DateTime = null, DateOnly? Date = null, TimeOnly? Time = null);
