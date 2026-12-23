using ILWorkFlow.Contracts.DashboardLayouts;
using ILWorkFlow.Contracts.WorkFlow.Attributes;

namespace ILWorkFlow.Infrastructure.Workflows.Rules;

/// <summary>A dashboard layout: the order of an attribute configuration version's dashboard attributes (for_dashboard).</summary>
public static class DashboardLayout
{
    /// <summary>The dashboard attributes in configuration order.</summary>
    public static IReadOnlyList<AttributeConfigurationAttribute> Attributes(AttributeConfigurationPayload configuration) =>
        InstanceData.Attributes(configuration).Where(a => a.ForDashboard == true).ToList();

    /// <summary>The columns in the <paramref name="saved"/> key order, or in configuration order when nothing is saved.
    /// Names always come from the configuration.</summary>
    public static IReadOnlyList<DashboardColumn> Columns(AttributeConfigurationPayload configuration, IReadOnlyList<string>? saved)
    {
        var attributes = Attributes(configuration);
        // The configuration can be edited after the layout was saved: skip keys it no longer has, put its new ones last.
        var ordered = (saved ?? []).Select(key => attributes.FirstOrDefault(a => a.AttributeKey == key))
            .OfType<AttributeConfigurationAttribute>().Union(attributes);
        return ordered.Select((a, i) => new DashboardColumn(i + 1, a.AttributeKey, a.DisplayName)).ToList();
    }
}
