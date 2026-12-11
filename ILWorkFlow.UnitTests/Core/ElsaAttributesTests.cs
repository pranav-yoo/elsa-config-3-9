using System.Text.Json;
using ILWorkFlow.Core.WorkflowInstances;
using static ILWorkFlow.UnitTests.SetupFactory;

namespace ILWorkFlow.UnitTests.Core;

public class ElsaAttributesTests
{
    private static Dictionary<string, JsonElement> Values(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    [Fact]
    public void Elsa_gets_only_the_declared_attributes_that_have_a_value()
    {
        var sent = InstanceData.ForElsa(TestAttributes, Values("""{ "amount": 4000, "region": "EU", "due": "", "note": "not declared" }"""));
        Assert.Equal("""{"amount":4000,"region":"EU"}""", JsonSerializer.Serialize(sent));
    }

    [Fact]
    public void Numbers_and_booleans_typed_as_text_reach_Elsa_in_their_type()
    {
        var sent = InstanceData.ForElsa(TestAttributes, Values("""{ "amount": "1200.50", "urgent": "true" }"""));
        Assert.Equal("""{"amount":1200.50,"urgent":true}""", JsonSerializer.Serialize(sent));
    }

    [Fact]
    public void Text_that_is_not_a_number_is_passed_on_for_Elsa_to_reject() =>
        Assert.Equal(JsonValueKind.String, InstanceData.ForElsa(TestAttributes, Values("""{ "amount": "lots" }"""))["amount"].ValueKind);

    [Fact]
    public void Declared_attributes_must_be_applicable_in_workflow()
    {
        var configuration = new[]
        {
            Attribute("amount", applicable: true), Attribute("urgent", applicable: false), Attribute("region", applicable: null)
        };
        // urgent is switched off, region does not say, due is not in the attribute configuration at all.
        Assert.Equal(["urgent", "region", "due"], InstanceData.NotApplicableInWorkflow(TestAttributes, configuration));
    }

    private static ILWorkFlow.Contracts.WorkFlow.Attributes.AttributeConfigurationAttribute Attribute(string key, bool? applicable) =>
        new(1, key, key, "STRING", null, null, null, null, null, null, null, null, null, null, ApplicableInWorkflow: applicable, OnlyForSystem: null);
}
