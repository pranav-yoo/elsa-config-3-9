using System.Text.Json;

namespace IlWorkflow.UnitTests.Core;

public class AttributeConfigurationTests
{
    // The API's request/response policy (ApiServiceCollectionExtensions).
    private static readonly JsonSerializerOptions Api = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    [Fact]
    public void A_setup_names_its_attribute_configuration_version()
    {
        var setup = JsonSerializer.Deserialize<WorkflowSetup>("""{ "start_stage": "A", "stages": [], "attr_config_version_id": 2 }""", Api)!;
        Assert.Equal(2, setup.AttrConfigVersionId);

        // Stored JSON keeps it, and a setup without one stays as it was before.
        Assert.Equal(2, ConfigurationJson.Read<WorkflowSetup>(ConfigurationJson.Write(setup)).AttrConfigVersionId);
        Assert.DoesNotContain("attrConfigVersionId", ConfigurationJson.Write(setup with { AttrConfigVersionId = null }));
    }

    [Fact]
    public void A_saved_configuration_keeps_its_attribute_configuration_version()
    {
        var request = JsonSerializer.Deserialize<IlWorkflow.Contracts.WorkflowConfigurations.Requests.WorkflowSetupRequest>(
            """{ "start_stage": "A", "stages": [], "attr_config_version_id": 2 }""", Api)!;
        Assert.Equal(2, request.ToSetup().AttrConfigVersionId);
    }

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
