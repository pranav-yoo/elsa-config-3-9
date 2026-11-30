using IlWorkflow.Core.Tickets.Validators;
using System.Text.Json;
using static IlWorkflow.UnitTests.SetupFactory;

namespace IlWorkflow.UnitTests.Core;

public class TicketAttributesValidatorTests
{
    private static string[] Errors(string json) =>
        new TicketAttributesValidator(TestAttributes).Validate(JsonDocument.Parse(json).RootElement.Clone()).Errors.Select(e => e.ErrorMessage).ToArray();

    [Fact] public void Declared_values_of_the_right_type_pass() =>
        Assert.Empty(Errors("""{"amount":9000,"urgent":true,"region":"EU","due":"2026-12-31"}"""));

    [Fact] public void An_undeclared_attribute_is_rejected() => Assert.Contains(Errors("""{"amount":1,"amout":2}"""), e => e.Contains("'amout' is not declared"));

    [Fact] public void A_required_attribute_must_be_present() => Assert.Contains(Errors("""{"urgent":false}"""), e => e.Contains("'amount' is required"));

    [Theory]
    [InlineData("""{"amount":"9000"}""", "a number")]
    [InlineData("""{"amount":1,"urgent":"yes"}""", "true or false")]
    [InlineData("""{"amount":1,"region":"ASIA"}""", "one of: EU, US")]
    [InlineData("""{"amount":1,"due":"31/12/2026"}""", "a date (yyyy-MM-dd)")]
    public void Wrong_types_are_rejected(string json, string expected) => Assert.Contains(Errors(json), e => e.Contains(expected));
}
