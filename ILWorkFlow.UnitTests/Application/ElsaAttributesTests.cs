using System.Text.Json;
using static ILWorkFlow.UnitTests.SetupFactory;

namespace ILWorkFlow.UnitTests.Application;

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
    public void A_number_for_a_String_becomes_text_and_a_date_time_for_a_Date_becomes_a_date()
    {
        var sent = InstanceData.ForElsa(TestAttributes, Values("""{ "amount": 1, "region": 101, "due": "2026-12-01T00:00:00" }"""));
        Assert.Equal("""{"amount":1,"region":"101","due":"2026-12-01"}""", JsonSerializer.Serialize(sent));
        Assert.Empty(new TicketAttributesValidator(TestAttributes).Validate(JsonSerializer.SerializeToElement(sent)).Errors);
    }

    [Fact]
    public void Workflow_attributes_are_the_applicable_ones_typed_by_data_type()
    {
        var configuration = new ILWorkFlow.Contracts.WorkFlow.Attributes.AttributeConfigurationPayload([new(1, "CLAIM", "Claim", null,
        [
            Attribute(1, "amount", "Decimal", applicable: true, mandatory: true), Attribute(2, "urgent", "Boolean", applicable: true),
            Attribute(3, "region", "Dropdown", applicable: true), Attribute(4, "due", "Date", applicable: true),
            Attribute(5, "note", "Text", applicable: false), Attribute(6, "memo", "Text", applicable: null),
        ], null)]);
        // note is switched off and memo does not say: neither routes the workflow. A Dropdown is a String.
        Assert.Equal(TestAttributes, InstanceData.WorkflowAttributes(configuration));
    }

    [Fact]
    public void A_stored_Choice_attribute_reads_as_String() =>
        Assert.Equal(new AttributeDefinition("region", AttributeType.String, Required: true),
            ILWorkFlow.Infrastructure.Common.ConfigurationJson.Read<AttributeDefinition>("""{ "key": "region", "type": "Choice", "required": true, "choices": ["EU", "US"] }"""));

    private static ILWorkFlow.Contracts.WorkFlow.Attributes.AttributeConfigurationAttribute Attribute(int sequence, string key, string dataType,
        bool? applicable, bool mandatory = false) =>
        new(sequence, key, key, dataType, mandatory, null, null, null, null, null, null, null, null, null, ApplicableInWorkflow: applicable, OnlyForSystem: null);
}
