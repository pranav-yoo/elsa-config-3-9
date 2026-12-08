using static IlWorkflow.UnitTests.SetupFactory;

namespace IlWorkflow.UnitTests.Core;

public class WorkflowConfigurationValidatorTests
{
    // The groups that exist; the tests name groups after the person in them.
    private static readonly FakeGroups Existing = new()
    {
        ["alice"] = ["alice"], ["bob"] = ["bob"], ["pia"] = ["pia"], ["quinn"] = ["quinn"], ["g-alice"] = ["alice"], ["g-bob"] = ["bob"],
        ["g-amy"] = ["amy"] // amy is not an approver
    };

    private static async Task<string[]> ErrorsAsync(WorkflowSetup setup)
    {
        var result = await new WorkflowConfigurationValidator(Existing, new FakeDirectory("alice", "bob", "pia", "quinn")).ValidateAsync(setup);
        return result.Errors.Select(error => error.ErrorMessage).ToArray();
    }

    [Fact]
    public async Task A_consistent_setup_is_valid() => Assert.Empty(await ErrorsAsync(TwoStages()));

    [Fact]
    public async Task An_attribute_version_id_is_accepted() =>
        Assert.Empty(await ErrorsAsync(TwoStages() with { AttributeVersionId = "attr-v3" }));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_attribute_version_id_is_rejected(string id) =>
        Assert.Contains("attribute_version_id cannot be blank and can have at most 128 characters.",
            await ErrorsAsync(TwoStages() with { AttributeVersionId = id }));

    [Fact]
    public async Task Unknown_start_stage_is_rejected() =>
        Assert.Contains(await ErrorsAsync(TwoStages() with { StartStage = "Z" }), e => e.Contains("Start stage 'Z'"));

    [Fact]
    public async Task Duplicate_stage_keys_are_rejected()
    {
        var setup = TwoStages();
        var errors = await ErrorsAsync(setup with { Stages = [setup.Stages[0], setup.Stages[0]] });
        Assert.Contains(errors, e => e.Contains("used more than once"));
    }

    [Fact]
    public async Task A_stage_without_actions_is_rejected()
    {
        var setup = TwoStages() with { Stages = [Stage("A", ["alice"], [])] };
        Assert.Contains(await ErrorsAsync(setup), e => e.Contains("needs at least one action"));
    }

    [Fact]
    public async Task Resubmit_is_reserved_for_correction_tasks()
    {
        var setup = TwoStages() with { Stages = [Stage("A", ["alice"], [Action("RESUBMIT", DestinationKind.End)])] };
        Assert.Contains(await ErrorsAsync(setup), e => e.Contains("reserved"));
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("2FAST")]
    public async Task Action_keys_must_be_upper_case(string key)
    {
        var setup = TwoStages() with { Stages = [Stage("A", ["alice"], [Action(key, DestinationKind.End)])] };
        Assert.Contains(await ErrorsAsync(setup), e => e.Contains("UPPER_CASE"));
    }

    [Fact]
    public async Task A_destination_must_point_to_an_existing_stage()
    {
        var setup = TwoStages() with { Stages = [Stage("A", ["alice"], [Action("APPROVE", DestinationKind.Stage, "NOPE")])] };
        Assert.Contains(await ErrorsAsync(setup), e => e.Contains("stage_keys must name existing stages"));
    }

    [Fact]
    public async Task Every_group_the_setup_names_must_exist()
    {
        var setup = TwoStages() with { SupervisorGroups = ["ghost-1"], ObserverGroups = ["ghost-2"] };
        setup = setup with { Stages = [setup.Stages[0] with { ObserverGroups = ["ghost-3"] }, Stage("B", ["ghost-4"], [Action("APPROVE", DestinationKind.End)])] };
        var errors = await ErrorsAsync(setup);
        foreach (var ghost in new[] { "ghost-1", "ghost-2", "ghost-3", "ghost-4" })
            Assert.Contains($"Group '{ghost}' does not exist.", errors);
    }

    [Fact]
    public async Task A_stage_needs_at_least_one_group() =>
        Assert.Contains(await ErrorsAsync(TwoStages() with { Stages = [Stage("A", [], [Action("APPROVE", DestinationKind.End)])] }),
            e => e.Contains("at least one group"));

    /// <summary>A forks to Q and R; both lead to J, which waits for All or Any of them.</summary>
    private static WorkflowSetup ForkSetup(JoinMode? join = JoinMode.All, StageAction[]? branchActions = null)
    {
        StageAction[] toJoin = branchActions ?? [Action("APPROVE", DestinationKind.Stage, "J"), Action("REJECT", DestinationKind.End, reason: true)];
        return new("A",
        [
            Stage("A", ["alice"], [Fork("SEND", "Q", "R")]),
            Stage("Q", ["quinn"], toJoin), Stage("R", ["bob"], toJoin),
            Stage("J", ["pia"], [Action("APPROVE", DestinationKind.End)], join: join)
        ]);
    }

    [Theory]
    [InlineData(JoinMode.All)]
    [InlineData(JoinMode.Any)]
    public async Task A_fork_with_a_join_stage_is_valid(JoinMode join) => Assert.Empty(await ErrorsAsync(ForkSetup(join)));

    [Fact]
    public async Task The_join_stage_must_say_all_or_any() =>
        Assert.Contains(await ErrorsAsync(ForkSetup(join: null)), e => e.Contains("\"join\""));

    [Fact]
    public async Task Join_is_only_for_the_stage_branches_meet_at()
    {
        var setup = TwoStages();
        var withJoin = setup with { Stages = [setup.Stages[0], setup.Stages[1] with { Join = JoinMode.All }] };
        Assert.Contains(await ErrorsAsync(withJoin), e => e.Contains("no fork leads to it"));
    }


    [Fact]
    public async Task Branches_must_lead_to_the_same_join_stage()
    {
        var setup = ForkSetup();
        var other = Stage("X", ["pia"], [Action("APPROVE", DestinationKind.End)], join: JoinMode.All);
        var split = setup with { Stages = [setup.Stages[0], setup.Stages[1], Stage("R", ["bob"], [Action("APPROVE", DestinationKind.Stage, "X")]), setup.Stages[3], other] };
        Assert.Contains(await ErrorsAsync(split), e => e.Contains("same join stage"));
    }

    [Fact]
    public async Task Branches_cannot_send_the_ticket_back_for_correction()
    {
        var setup = ForkSetup(branchActions: [Action("APPROVE", DestinationKind.Stage, "J"), Action("REJECT", DestinationKind.Correction, "A")]);
        Assert.Contains(await ErrorsAsync(setup), e => e.Contains("can only go to the join stage or End"));
    }

    [Fact]
    public async Task Branches_and_the_join_are_only_reachable_through_their_fork()
    {
        var setup = ForkSetup();
        var sneaky = setup with { Stages = [Stage("A", ["alice"], [Fork("SEND", "Q", "R"), Action("SKIP", DestinationKind.Stage, "J")]), .. setup.Stages.Skip(1)] };
        Assert.Contains(await ErrorsAsync(sneaky), e => e.Contains("can only be reached through its parallel fork"));
    }

    [Fact]
    public async Task The_start_stage_cannot_be_a_branch()
    {
        Assert.Contains(await ErrorsAsync(ForkSetup() with { StartStage = "Q" }), e => e.Contains("start stage cannot be a parallel branch"));
    }

    [Fact]
    public async Task Unknown_enum_values_list_the_allowed_names()
    {
        var setup = TwoStages();
        var bad = setup with { Stages = [setup.Stages[0] with { Assignment = new((AssignmentPolicy)(-1), ["alice"]) }, setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(bad), e => e.Contains("assignment.policy must be one of: Bucket, Specific, RoundRobin, BestAvailable"));
        var badKind = setup with { Stages = [Stage("A", ["alice"], [new StageAction("APPROVE", null, (DestinationKind)(-1))]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(badKind), e => e.Contains("kind must be one of: Stage, Correction, End"));
    }

    [Fact]
    public async Task End_takes_no_stage_keys_and_correction_exactly_one()
    {
        var setup = TwoStages();
        var end = setup with { Stages = [Stage("A", ["alice"], [new StageAction("APPROVE", null, DestinationKind.End, ["B"])]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(end), e => e.Contains("kind End takes no stage_keys"));
        var correction = setup with { Stages = [Stage("A", ["alice"], [new StageAction("REJECT", null, DestinationKind.Correction, ["A", "B"])]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(correction), e => e.Contains("exactly one stage key"));
    }

    [Fact]
    public async Task Assignment_rules_need_the_specific_policy_and_a_member_of_the_stage_groups()
    {
        var rule = new AssignmentRule([When("amount", ConditionOperator.GreaterThan, 5000)], "alice"); // alice is in the stage group "alice"
        var setup = TwoStages();
        var bucket = setup with { Stages = [Stage("A", ["alice", "bob"], [Action("APPROVE", DestinationKind.End)], rules: [rule]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(bucket), e => e.Contains("need policy Specific"));
        var unknownUser = setup with { Stages = [Stage("A", ["alice", "bob"], [Action("APPROVE", DestinationKind.End)], AssignmentPolicy.Specific, rules: [rule with { AssignTo = "nobody" }]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(unknownUser), e => e.Contains("assign_to 'nobody' is not a member of the stage's groups"));
        var notApprover = setup with { Stages = [Stage("A", ["g-amy"], [Action("APPROVE", DestinationKind.End)], AssignmentPolicy.Specific, rules: [rule with { AssignTo = "amy" }]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(notApprover), e => e.Contains("assign_to 'amy' lacks the Approver role"));
        var fine = setup with { Stages = [Stage("A", ["alice", "bob"], [Action("APPROVE", DestinationKind.End)], AssignmentPolicy.Specific, rules: [rule]), setup.Stages[1]] };
        Assert.Empty(await ErrorsAsync(fine));
    }

    [Fact]
    public async Task Rule_conditions_are_checked()
    {
        var setup = TwoStages();
        RouteRule Rule(params Condition[] conditions) => new(conditions, DestinationKind.End);
        var empty = setup with { Stages = [Stage("A", ["alice"], [Action("APPROVE", DestinationKind.End, rules: [Rule()])]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(empty), e => e.Contains("at least one condition"));
        var badOperator = setup with { Stages = [Stage("A", ["alice"], [Action("APPROVE", DestinationKind.End, rules: [Rule(When("amount", (ConditionOperator)(-1), 1))])]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(badOperator), e => e.Contains("operator must be one of: Equals, NotEquals"));
        var orderedBoolean = setup with { Stages = [Stage("A", ["alice"], [Action("APPROVE", DestinationKind.End, rules: [Rule(When("urgent", ConditionOperator.GreaterThan, true))])]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(orderedBoolean), e => e.Contains("needs a Number or Date attribute"));
        var undeclared = setup with { Stages = [Stage("A", ["alice"], [Action("APPROVE", DestinationKind.End, rules: [Rule(When("colour", ConditionOperator.Equals, "red"))])]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(undeclared), e => e.Contains("'colour' is not declared"));
        var wrongType = setup with { Stages = [Stage("A", ["alice"], [Action("APPROVE", DestinationKind.End, rules: [Rule(When("region", ConditionOperator.Equals, "ASIA"))])]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(wrongType), e => e.Contains("must be one of: EU, US"));
    }

    [Fact]
    public async Task A_rule_route_must_point_to_an_existing_stage()
    {
        var setup = TwoStages();
        var rule = new RouteRule([When("amount", ConditionOperator.GreaterThan, 5000)], DestinationKind.Stage, ["Z"]);
        var bad = setup with { Stages = [Stage("A", ["alice"], [Action("APPROVE", DestinationKind.Stage, "B", rules: [rule])]), setup.Stages[1]] };
        Assert.Contains(await ErrorsAsync(bad), e => e.Contains("rule 1: stage_keys must name existing stages"));
    }

    [Fact]
    public async Task Attributes_need_unique_keys_and_choices_only_for_choice()
    {
        var setup = TwoStages();
        Assert.Contains(await ErrorsAsync(setup with { Attributes = [new("amount", AttributeType.Number), new("amount", AttributeType.String)] }), e => e.Contains("declared more than once"));
        Assert.Contains(await ErrorsAsync(setup with { Attributes = [new("kind", AttributeType.Choice)] }), e => e.Contains("needs distinct, non-empty choices"));
        Assert.Contains(await ErrorsAsync(setup with { Attributes = [new("note", AttributeType.String, Choices: ["a"])] }), e => e.Contains("only for type Choice"));
        Assert.Contains(await ErrorsAsync(setup with { Attributes = [new("bad key", AttributeType.String)] }), e => e.Contains("Attribute key 'bad key'"));
    }
}
