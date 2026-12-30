using System.Text.Json;
using ILWorkFlow.Contracts.WorkflowConfigurations.Requests;

namespace ILWorkFlow.UnitTests.Application;

public class AttributeConfigurationTests
{
    // The API's request/response policy (ApiServiceCollectionExtensions).
    private static readonly JsonSerializerOptions Api = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    [Fact]
    public void A_save_request_names_its_attribute_configuration_version_next_to_the_definition()
    {
        var request = JsonSerializer.Deserialize<SaveConfigurationRequest>(
            """{ "workflow_definition_id": "claims", "attr_config_version_id": 2, "configuration": { "start_stage": "A", "stages": [] } }""", Api)!;
        Assert.Equal(2, request.AttrConfigVersionId);
    }

    [Fact]
    public void Inside_configuration_it_is_rejected_rather_than_silently_dropped() =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SaveConfigurationRequest>(
            """{ "workflow_definition_id": "claims", "configuration": { "start_stage": "A", "stages": [], "attr_config_version_id": 2 } }""", Api));

    [Theory]
    [InlineData("""[{ "key": "forged", "type": "Number" }]""")]
    [InlineData("null")]
    [InlineData("\"anything\"")]
    public void Attributes_inside_configuration_are_accepted_and_ignored(string sent)
    {
        var request = JsonSerializer.Deserialize<SaveConfigurationRequest>(
            $$"""{ "configuration": { "start_stage": "A", "stages": [], "attributes": {{sent}} } }""", Api)!;
        Assert.Empty(request.Configuration.ToSetup([]).Attributes!);
    }

    [Fact]
    public void A_stored_setup_that_still_holds_the_old_key_reads() =>
        Assert.Equal("A", ConfigurationJson.Read<WorkflowSetup>("""{ "startStage": "A", "stages": [], "attrConfigVersionId": 2 }""").StartStage);

    [Fact]
    public void The_sample_reads_as_a_save_request()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "attribute-configuration.json"));
        var request = JsonSerializer.Deserialize<SaveAttributeConfigurationRequest>(json, Api)!;

        Assert.Equal(1, request.AttrConfigVersionId);
        var section = Assert.Single(request.Configuration!.Section);
        var amount = section.Attributes.Single(a => a.AttributeKey == "claimAmount");
        Assert.True(amount.IsSearchable);
        Assert.True(amount.ForDashboard);
        Assert.Equal(2m, amount.DefaultValue!.Round!.Scale);
        Assert.Equal("incidentDate", Assert.Single(Assert.Single(section.SubSection!).Attributes).AttributeKey);
    }
}
