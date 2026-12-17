using System.Text.Json;
using ILWorkFlow.Contracts.Tasks.Requests;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Contracts.WorkflowInstances;
using static ILWorkFlow.UnitTests.SetupFactory;

namespace ILWorkFlow.UnitTests.Application;

public class InstanceValidatorTests
{
    private static readonly JsonSerializerOptions Api = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    // CLAIM { claimAmount Decimal*, region Dropdown*, note Text } / INCIDENT { incidentDate Date }; * = mandatory.
    private static readonly AttributeConfigurationPayload Sample = JsonSerializer.Deserialize<SaveAttributeConfigurationRequest>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "attribute-configuration.json")), Api)!.Configuration!;

    private static IReadOnlyList<InstanceSection> Data(string json) => JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(json, Api)!;

    private static (string Field, string Message)[] Errors<T>(FluentValidation.IValidator<T> validator, T value) =>
        validator.Validate(value).Errors.Select(e => (e.PropertyName, e.ErrorMessage)).ToArray();

    // ---- save request shape

    [Fact]
    public void A_new_instance_names_its_workflow_and_a_save_type() =>
        Assert.Equal([("save_type", "save_type must be DRAFT or SUBMIT."), ("workflow_definition_id", "A new instance needs workflow_definition_id; later saves send instance_number.")],
            Errors(new SaveInstanceRequestValidator(), new SaveInstanceRequest("PUBLISH", null, null, null, [])));

    [Fact]
    public void A_later_save_must_send_the_row_version_it_read() =>
        Assert.Equal([("row_version", "row_version is required with instance_number.")],
            Errors(new SaveInstanceRequestValidator(), new SaveInstanceRequest("draft", null, "2612000001", null, [])));

    // ---- data against the configuration

    [Fact]
    public void Draft_checks_layout_and_keys_but_not_mandatory_values() =>
        Assert.Equal([("data", "Attribute 'typo' is not in section 'CLAIM'."), ("data", "Attribute 'typo' is sent more than once.")],
            Errors(new InstanceDataValidator(Sample, submit: false), Data("""
                [{ "section_code": "CLAIM", "attributes": [{ "attribute_key": "typo", "attribute_value": 1 }, { "attribute_key": "typo", "attribute_value": 2 }] }]
                """)));

    [Fact]
    public void Submit_names_each_missing_mandatory_attribute_as_its_field() =>
        Assert.Equal([("claimAmount", "'claimAmount' is mandatory."), ("region", "'region' is mandatory.")],
            Errors(new InstanceDataValidator(Sample, submit: true), Data("""[{ "section_code": "CLAIM", "attributes": [] }]""")));

    // ---- action against the stage (TwoStages: stage A offers APPROVE and REJECT, which requires a reason)

    private static readonly StageDefinition Review = TwoStages().Stages[0];

    [Fact]
    public void An_action_must_be_one_of_the_stage_buttons() =>
        Assert.Equal([("action_key", "Unknown action 'NOPE' for this stage.")],
            Errors(new InstanceActionRequestValidator(Review), new InstanceActionRequest("2612000001", "NOPE", null, 1)));

    [Fact]
    public void An_action_that_requires_a_reason_needs_a_remark()
    {
        Assert.Single(Errors(new InstanceActionRequestValidator(Review), new InstanceActionRequest("2612000001", "reject", " ", 1)), e => e.Field == "remark");
        Assert.Empty(Errors(new InstanceActionRequestValidator(Review), new InstanceActionRequest("2612000001", "REJECT", "too high", 1)));
    }

    // ---- search

    private static InstanceSearchFilter Filter(SearchOperator? op, string valueJson) => new("claimAmount", op, JsonDocument.Parse(valueJson).RootElement.Clone());

    [Fact]
    public void Search_accepts_numbers_text_and_dates()
    {
        var request = new InstanceSearchRequest([Filter(SearchOperator.Gt, "5000"), Filter(SearchOperator.Contains, "\"eu\""), Filter(SearchOperator.Lte, "\"2026-12-01\"")], Status: "open");
        Assert.Empty(Errors(new InstanceSearchRequestValidator(), request));
    }

    [Fact]
    public void Search_rejects_unknown_operators_values_and_statuses() =>
        Assert.Equal(
        [
            ("filters[0].operator", "operator is required: Eq, Gt, Gte, Lt, Lte or Contains."),
            ("filters[1].operator", "operator is required: Eq, Gt, Gte, Lt, Lte or Contains."),
            ("filters[2].value", "Gt needs a number, date (yyyy-MM-dd), date-time or time."),
            ("filters[3].value", "Contains needs a string."),
            ("status", "status must be DRAFT, OPEN, COMPLETED or CANCELLED.")
        ],
        Errors(new InstanceSearchRequestValidator(), new InstanceSearchRequest([Filter(null, "1"), Filter((SearchOperator)99, "1"), Filter(SearchOperator.Gt, "\"soon\""), Filter(SearchOperator.Contains, "5")], Status: "LOST")));
}
