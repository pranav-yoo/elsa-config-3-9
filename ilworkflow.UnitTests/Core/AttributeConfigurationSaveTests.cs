using System.Text.Json;
using IlWorkflow.Contracts.AttributeConfigurations;
using IlWorkflow.Core.AttributeConfigurations;

namespace IlWorkflow.UnitTests.Core;

public class AttributeConfigurationSaveTests
{
    private static readonly JsonSerializerOptions Api = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private static SaveAttributeConfigurationRequest Sample() => JsonSerializer.Deserialize<SaveAttributeConfigurationRequest>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "attribute-configuration.json")), Api)!;

    [Fact]
    public void The_sample_is_a_valid_save() => Assert.Empty(AttributeConfigurationRules.Errors(Sample()));

    [Fact]
    public void Definition_version_and_sections_are_required() =>
        Assert.Equal(3, AttributeConfigurationRules.Errors(new SaveAttributeConfigurationRequest()).Count);

    [Fact]
    public void An_attribute_key_may_appear_once_in_the_whole_configuration()
    {
        var claim = Sample().Configuration!.Section[0]; // its INCIDENT sub-section holds incidentDate
        var request = Sample() with { Configuration = new([claim, claim with { SectionCode = "COPY" }]) };
        Assert.Contains(AttributeConfigurationRules.Errors(request), e => e.Contains("'claimAmount'") && e.Contains("more than once"));
    }

    [Fact]
    public void Every_attribute_needs_a_key()
    {
        var claim = Sample().Configuration!.Section[0];
        var request = Sample() with { Configuration = new([claim with { Attributes = [claim.Attributes[0] with { AttributeKey = " " }] }]) };
        Assert.Contains(AttributeConfigurationRules.Errors(request), e => e.Contains("attribute_key"));
    }
}
