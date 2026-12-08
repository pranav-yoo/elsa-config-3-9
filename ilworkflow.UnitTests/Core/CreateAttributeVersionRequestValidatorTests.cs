using System.Text.Json;
using IlWorkflow.Contracts.AttributeConfigurations;
using IlWorkflow.Core.AttributeConfigurations.Validators;

namespace IlWorkflow.UnitTests.Core;

public class CreateAttributeVersionRequestValidatorTests
{
    private static readonly CreateAttributeVersionRequestValidator Validator = new();

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string[] Errors(string? definitionId, JsonElement? configuration) =>
        [.. Validator.Validate(new CreateAttributeVersionRequest(definitionId, configuration)).Errors.Select(x => x.ErrorMessage)];

    [Fact]
    public void A_definition_id_and_any_json_object_are_accepted() =>
        Assert.Empty(Errors("claims-v1", Json("""{ "sections": [ { "key": "claim", "subsections": [] } ] }""")));

    [Fact]
    public void An_empty_object_is_accepted_until_the_section_structure_is_defined() => Assert.Empty(Errors("claims-v1", Json("{}")));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void The_definition_id_is_required(string? definitionId) =>
        Assert.Equal(["workflow_definition_id is required."], Errors(definitionId, Json("{}")));

    [Fact]
    public void The_definition_id_must_have_the_workflow_definition_format() =>
        Assert.Equal(["workflow_definition_id must start with a letter or digit and use only letters, digits, '_' or '-' (max 128 characters)."],
            Errors("bad id!", Json("{}")));

    [Theory]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    [InlineData("null")]
    public void The_configuration_must_be_a_json_object(string json) =>
        Assert.Equal(["configuration is required and must be a JSON object."], Errors("claims-v1", Json(json)));

    [Fact]
    public void A_missing_configuration_is_rejected() =>
        Assert.Equal(["configuration is required and must be a JSON object."], Errors("claims-v1", null));
}
