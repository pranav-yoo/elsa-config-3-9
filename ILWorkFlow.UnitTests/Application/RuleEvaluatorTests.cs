using static ILWorkFlow.UnitTests.SetupFactory;

namespace ILWorkFlow.UnitTests.Application;

public class RuleEvaluatorTests
{
    private static readonly System.Text.Json.JsonElement Ticket = Attributes(new { amount = 7500, region = "EU", urgent = true, due = "2026-12-01" });

    [Theory]
    [InlineData(ConditionOperator.GreaterThan, 5000, true)]
    [InlineData(ConditionOperator.LessThanOrEqual, 5000, false)]
    [InlineData(ConditionOperator.Equals, 7500, true)]
    [InlineData(ConditionOperator.NotEquals, 7500, false)]
    public void Numbers_compare_by_value(ConditionOperator op, int value, bool expected) =>
        Assert.Equal(expected, RuleEvaluator.Matches([When("amount", op, value)], Ticket));

    [Fact]
    public void Strings_and_iso_dates_compare_in_order()
    {
        Assert.True(RuleEvaluator.Matches([When("region", ConditionOperator.Equals, "EU")], Ticket));
        Assert.True(RuleEvaluator.Matches([When("due", ConditionOperator.LessThan, "2027-01-01")], Ticket));
    }

    [Fact]
    public void Booleans_support_only_equality()
    {
        Assert.True(RuleEvaluator.Matches([When("urgent", ConditionOperator.Equals, true)], Ticket));
        Assert.False(RuleEvaluator.Matches([When("urgent", ConditionOperator.GreaterThan, false)], Ticket));
    }

    [Fact]
    public void A_missing_attribute_or_another_type_never_matches()
    {
        Assert.False(RuleEvaluator.Matches([When("missing", ConditionOperator.NotEquals, "x")], Ticket));
        Assert.False(RuleEvaluator.Matches([When("amount", ConditionOperator.NotEquals, "7500")], Ticket));
    }

    [Fact]
    public void Conditions_without_a_group_must_all_match() =>
        Assert.False(RuleEvaluator.Matches([When("region", ConditionOperator.Equals, "EU"), When("amount", ConditionOperator.LessThan, 100)], Ticket));

    [Fact]
    public void One_condition_of_an_or_group_is_enough() =>
        Assert.True(RuleEvaluator.Matches(
            [When("region", ConditionOperator.Equals, "EU"), When("amount", ConditionOperator.LessThan, 100, orGroup: 1), When("urgent", ConditionOperator.Equals, true, orGroup: 1)],
            Ticket));

    [Fact]
    public void An_action_takes_its_first_matching_rule_else_its_own_route()
    {
        var action = Action("APPROVE", DestinationKind.Stage, "B", rules:
        [
            new RouteRule([When("amount", ConditionOperator.GreaterThan, 10000)], DestinationKind.Stage, ["CFO"]),
            new RouteRule([When("amount", ConditionOperator.GreaterThan, 5000)], DestinationKind.Stage, ["MANAGER"])
        ]);
        Assert.Equal("APPROVE:rule2", RuleEvaluator.ChooseRoute(action, Ticket).Port);
        Assert.Equal("APPROVE", RuleEvaluator.ChooseRoute(action, Attributes(new { amount = 10 })).Port);
    }
}
