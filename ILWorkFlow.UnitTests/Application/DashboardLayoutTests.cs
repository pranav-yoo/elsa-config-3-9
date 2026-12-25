using System.Text.Json;
using ILWorkFlow.Contracts.DashboardLayouts;
using ILWorkFlow.Application.Validator.DashboardLayouts;
using ILWorkFlow.Contracts.WorkFlow.Attributes;

namespace ILWorkFlow.UnitTests.Application;

public class DashboardLayoutTests
{
    private static readonly JsonSerializerOptions Api = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    // Dashboard attributes in the sample: claimAmount "Claim amount", region "Region" (note and incidentDate are not).
    private static readonly AttributeConfigurationPayload Sample = JsonSerializer.Deserialize<SaveAttributeConfigurationRequest>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "attribute-configuration.json")), Api)!.Configuration!;

    [Fact]
    public void Without_a_saved_order_the_dashboard_attributes_come_in_configuration_order() =>
        Assert.Equal([new DashboardColumn(1, "claimAmount", "Claim amount"), new DashboardColumn(2, "region", "Region")],
            DashboardLayout.Columns(Sample, saved: null));

    private static SaveDashboardLayoutRequest Save(params (int Sequence, string Key)[] columns) =>
        new("claims", 1, columns.Select(c => new DashboardColumn(c.Sequence, c.Key, "ignored")).ToList());

    private static string[] Errors(SaveDashboardLayoutRequest request) =>
        new SaveDashboardLayoutRequestValidator(DashboardLayout.Attributes(Sample)).Validate(request).Errors.Select(e => e.ErrorMessage).ToArray();

    [Fact]
    public void A_new_order_of_exactly_the_dashboard_attributes_is_accepted() =>
        Assert.Empty(Errors(Save((1, "region"), (2, "claimAmount"))));

    [Fact]
    public void Every_dashboard_attribute_must_be_placed() =>
        Assert.Equal(["Dashboard attribute 'claimAmount' is missing."], Errors(Save((1, "region"))));

    [Fact]
    public void Only_dashboard_attributes_may_be_placed() =>
        Assert.Equal(["'note' is not a dashboard attribute of this version.", "'typo' is not a dashboard attribute of this version."],
            Errors(Save((1, "region"), (2, "claimAmount"), (3, "note"), (4, "typo"))));

    [Fact]
    public void An_attribute_and_a_sequence_are_each_used_once() =>
        Assert.Equal(["'region' is placed more than once.", "Sequence 1 is used more than once."],
            Errors(Save((1, "region"), (1, "claimAmount"), (2, "region"))));

    [Fact]
    public void A_saved_order_is_returned_numbered_from_one_with_configuration_names() =>
        Assert.Equal([new DashboardColumn(1, "region", "Region"), new DashboardColumn(2, "claimAmount", "Claim amount")],
            DashboardLayout.Columns(Sample, saved: ["region", "claimAmount"]));

    // The attribute configuration was edited after the layout was saved: "note" left the dashboard, "claimAmount" joined it.
    [Fact]
    public void A_saved_order_that_drifted_skips_gone_attributes_and_puts_new_ones_last() =>
        Assert.Equal([new DashboardColumn(1, "region", "Region"), new DashboardColumn(2, "claimAmount", "Claim amount")],
            DashboardLayout.Columns(Sample, saved: ["note", "region"]));

    [Theory]
    [InlineData("DRAFT")]
    [InlineData("Active")] // the office stores upper case; anything else is not active
    public void A_layout_is_saved_only_once_its_attribute_configuration_is_ACTIVE(string status) =>
        Assert.True(SaveDashboardLayoutRequestValidator.IsLocked(status) is false);

    [Fact]
    public void An_ACTIVE_attribute_configuration_takes_a_layout() => Assert.True(SaveDashboardLayoutRequestValidator.IsLocked("ACTIVE"));
}
