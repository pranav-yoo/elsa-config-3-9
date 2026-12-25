using FluentValidation;

namespace ILWorkFlow.UnitTests.Application;

public class ValidationPatternsTests
{
    [Theory]
    [InlineData("A", true)]
    [InlineData("stage_2", true)]
    [InlineData("2stage", false)]
    [InlineData("a-b", false)]
    [InlineData(null, false)]
    public void Stage_keys(string? value, bool valid) => Assert.Equal(valid, ValidationPatterns.StageKey.IsMatch(value));

    [Theory]
    [InlineData("APPROVE", true)]
    [InlineData("REFER_UW", true)]
    [InlineData("approve", false)]
    [InlineData("APPROVE:rule1", false)] // ':' is kept free for rule ports
    public void Action_keys(string value, bool valid) => Assert.Equal(valid, ValidationPatterns.ActionKey.IsMatch(value));

    [Fact]
    public void The_rule_extension_names_the_field()
    {
        var validator = new InlineValidator<string?>();
        validator.RuleFor(x => x).Matches(ValidationPatterns.DefinitionId, "workflow_definition_id");
        var error = Assert.Single(validator.Validate("bad id!").Errors);
        Assert.Equal("workflow_definition_id must start with a letter or digit and use only letters, digits, '_' or '-' (max 128 characters).", error.ErrorMessage);
        Assert.True(validator.Validate("claims-v1").IsValid);
    }
}
