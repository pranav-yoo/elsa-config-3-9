using IlWorkflow.Contracts.AttributeConfigurations;

namespace IlWorkflow.Core.AttributeConfigurations;

/// <summary>What a saved attribute configuration must satisfy. attribute_key is unique across all sections and
/// sub-sections, because a workflow instance's data and search index are keyed by it alone.</summary>
public static class AttributeConfigurationRules
{
    public static IReadOnlyList<string> Errors(SaveAttributeConfigurationRequest request)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.WorkFlowDefinitionId)) errors.Add("work_flow_definition_id is required.");
        if (request.AttrConfigVersionId is not > 0) errors.Add("attr_config_version_id must be 1 or more.");
        if (request.Configuration?.Section is not { Count: > 0 } sections)
        {
            errors.Add("configuration.section needs at least one section.");
            return errors;
        }

        var keys = sections.SelectMany(section => (section.Attributes ?? [])
            .Concat((section.SubSection ?? []).SelectMany(sub => sub.Attributes ?? []))).Select(a => a.AttributeKey).ToList();
        if (keys.Any(string.IsNullOrWhiteSpace)) errors.Add("Every attribute needs an attribute_key.");
        errors.AddRange(keys.Where(key => !string.IsNullOrWhiteSpace(key)).GroupBy(key => key).Where(group => group.Count() > 1)
            .Select(group => $"attribute_key '{group.Key}' appears more than once."));
        return errors;
    }
}
