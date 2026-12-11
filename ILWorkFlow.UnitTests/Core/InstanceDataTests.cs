using System.Text.Json;
using ILWorkFlow.Contracts.AttributeConfigurations;
using ILWorkFlow.Contracts.WorkflowInstances;
using ILWorkFlow.Core.WorkflowInstances;

namespace ILWorkFlow.UnitTests.Core;

public class InstanceDataTests
{
    private static readonly JsonSerializerOptions Api = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    // The sample: CLAIM { claimAmount Decimal*, region Dropdown*, note Text } / INCIDENT { incidentDate Date }; * = mandatory.
    private static readonly AttributeConfigurationPayload Sample = JsonSerializer.Deserialize<SaveAttributeConfigurationRequest>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "attribute-configuration.json")), Api)!.Configuration!;

    private static IReadOnlyList<InstanceSection> Data(string json) => JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(json, Api)!;

    private static readonly IReadOnlyList<InstanceSection> Filled = Data("""
        [{ "section_code": "CLAIM",
           "attributes": [{ "attribute_key": "claimAmount", "attribute_value": "1200.50" }, { "attribute_key": "region", "attribute_value": "EU" }],
           "sub_section": [{ "sub_section_code": "INCIDENT", "attributes": [{ "attribute_key": "incidentDate", "attribute_value": "2026-12-01" }] }] }]
        """);

    [Fact]
    public void Values_are_read_from_sections_and_sub_sections()
    {
        var values = InstanceData.Values(Filled);
        Assert.Equal(["claimAmount", "region", "incidentDate"], values.Keys);
        Assert.Equal("EU", values["region"].GetString());
    }

    [Fact]
    public void A_key_sent_twice_is_rejected() =>
        Assert.Equal(ErrorCode.Validation, Assert.Throws<DomainException>(() => InstanceData.Values(Data("""
            [{ "section_code": "A", "attributes": [{ "attribute_key": "x", "attribute_value": 1 }, { "attribute_key": "x", "attribute_value": 2 }] }]
            """))).Error.Code);

    [Fact]
    public void Filled_data_misses_nothing_mandatory() =>
        Assert.Empty(InstanceData.MissingMandatory(InstanceData.Attributes(Sample), InstanceData.Values(Filled)));

    [Fact]
    public void Blank_and_absent_mandatory_values_are_missing() =>
        Assert.Equal(["claimAmount", "region"], InstanceData.MissingMandatory(InstanceData.Attributes(Sample), InstanceData.Values(Data("""
            [{ "section_code": "CLAIM", "attributes": [{ "attribute_key": "claimAmount", "attribute_value": "  " }] }]
            """))));

    [Fact]
    public void Only_searchable_filled_attributes_are_indexed_each_in_its_type()
    {
        var rows = InstanceData.SearchValues(InstanceData.Attributes(Sample), InstanceData.Values(Filled)).ToDictionary(row => row.Key);

        Assert.Equal(["claimAmount", "region", "incidentDate"], rows.Keys); // note is not searchable
        Assert.Equal(1200.50m, rows["claimAmount"].Number);
        Assert.Equal("EU", rows["region"].Text);
        Assert.Null(rows["region"].Number);
        Assert.Equal(new DateOnly(2026, 12, 1), rows["incidentDate"].Date);
        Assert.Equal("2026-12-01", rows["incidentDate"].Text); // text too, so eq on the exact string works for every type
    }

    [Fact]
    public void A_value_that_does_not_parse_as_its_type_is_kept_as_text_only()
    {
        var row = Assert.Single(InstanceData.SearchValues(InstanceData.Attributes(Sample), InstanceData.Values(Data("""
            [{ "section_code": "CLAIM", "attributes": [{ "attribute_key": "claimAmount", "attribute_value": "about 100" }] }]
            """))));
        Assert.Equal(("about 100", (decimal?)null), (row.Text, row.Number));
    }

    [Fact]
    public void Data_laid_out_like_its_configuration_has_no_layout_errors() => Assert.Empty(InstanceData.LayoutErrors(Sample, Filled));

    [Fact]
    public void Unknown_sections_sub_sections_and_attributes_and_misplaced_attributes_are_each_reported() =>
        Assert.Equal(
        [
            "Section 'NOPE' is not in the attribute configuration.",
            "Attribute 'ghost' is not in section 'CLAIM'.",
            "Attribute 'incidentDate' is not in section 'CLAIM'.", // it belongs to the INCIDENT sub-section
            "Sub-section 'NOPE' is not in section 'CLAIM'."
        ],
        InstanceData.LayoutErrors(Sample, Data("""
            [{ "section_code": "NOPE", "attributes": [] },
             { "section_code": "CLAIM",
               "attributes": [{ "attribute_key": "ghost", "attribute_value": 1 }, { "attribute_key": "incidentDate", "attribute_value": "2026-12-01" }],
               "sub_section": [{ "sub_section_code": "NOPE", "attributes": [] }] }]
            """)));

    [Fact]
    public void A_configuration_that_repeats_a_key_cannot_be_used()
    {
        var claim = Sample.Section[0];
        var repeated = new AttributeConfigurationPayload([claim, claim]);
        Assert.Equal(ErrorCode.Conflict, Assert.Throws<DomainException>(() => InstanceData.Attributes(repeated)).Error.Code);
    }
}
