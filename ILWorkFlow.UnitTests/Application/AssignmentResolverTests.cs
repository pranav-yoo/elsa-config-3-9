using static ILWorkFlow.UnitTests.SetupFactory;

namespace ILWorkFlow.UnitTests.Application;

public class AssignmentResolverTests
{
    // Two groups that share bob: the combined list is alice, bob, carl (no duplicates, sorted by id).
    private static readonly FakeGroups Groups = new() { ["g-a"] = ["bob", "alice"], ["g-b"] = ["carl", "bob"], ["g-empty"] = [] };

    private static Task<ResolvedAssignment> ResolveAsync(AssignmentDefinition assignment, FakeLoad? load = null, object? ticket = null,
        string[]? approvers = null) =>
        new AssignmentResolver(Groups, new FakeDirectory(approvers ?? ["alice", "bob", "carl"]), load ?? new FakeLoad())
            .ResolveAsync(assignment, Attributes(ticket ?? new { }), "wf", "A", CancellationToken.None);

    [Fact]
    public async Task A_bucket_gives_the_task_to_the_stage_groups_to_claim()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.Bucket, ["g-a", "g-b"]));
        Assert.Equal(["g-a", "g-b"], result.Groups);
        Assert.Null(result.Assignee);
        Assert.False(result.Blocked);
    }

    // Specific: the first rule that matches the ticket assigns the task to its user (a member of the stage groups);
    // otherwise the stage groups share it.
    private static AssignmentDefinition BigClaimsTo(string user) =>
        new(AssignmentPolicy.Specific, ["g-a"], [new([When("amount", ConditionOperator.GreaterThan, 5000)], user)]);

    [Fact]
    public async Task A_matching_rule_assigns_the_task_to_its_user()
    {
        var result = await ResolveAsync(BigClaimsTo("alice"), ticket: new { amount = 9000 });
        Assert.Equal("alice", result.Assignee);
        Assert.Equal(["g-a"], result.Groups); // if alice releases it, the stage groups can claim it
    }

    [Fact]
    public async Task Without_a_matching_rule_the_stage_groups_get_the_task()
    {
        var result = await ResolveAsync(BigClaimsTo("alice"), ticket: new { amount = 10 });
        Assert.Equal(["g-a"], result.Groups);
        Assert.Null(result.Assignee);
    }

    [Fact]
    public async Task A_rule_user_who_left_the_stage_groups_falls_back_to_the_pool()
    {
        var result = await ResolveAsync(BigClaimsTo("carl"), ticket: new { amount = 9000 }); // carl is only in g-b
        Assert.Null(result.Assignee);
        Assert.Equal(["g-a"], result.Groups);
    }

    [Fact]
    public async Task A_rule_user_who_cannot_complete_tasks_falls_back_to_the_pool()
    {
        var result = await ResolveAsync(BigClaimsTo("alice"), ticket: new { amount = 9000 }, approvers: ["bob"]);
        Assert.Null(result.Assignee);
    }

    [Fact]
    public async Task Round_robin_takes_turns_over_all_group_members_sorted_by_id()
    {
        var load = new FakeLoad();
        var owners = new List<string>();
        for (var ticket = 0; ticket < 4; ticket++)
        {
            owners.Add((await ResolveAsync(new(AssignmentPolicy.RoundRobin, ["g-a", "g-b"]), load)).Assignee!);
            load.StageTasks++; // Elsa has now created this ticket's task
        }
        Assert.Equal(["alice", "bob", "carl", "alice"], owners);
    }

    [Fact]
    public async Task Round_robin_keeps_the_groups_as_candidates_so_a_release_returns_the_task_to_them()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.RoundRobin, ["g-a", "g-b"]));
        Assert.Equal(["g-a", "g-b"], result.Groups);
    }

    [Fact]
    public async Task Round_robin_skips_members_who_cannot_review()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.RoundRobin, ["g-a", "g-b"]), approvers: ["carl"]);
        Assert.Equal("carl", result.Assignee);
    }

    [Fact]
    public async Task Best_available_picks_the_member_with_the_fewest_open_tasks()
    {
        var load = new FakeLoad(new() { ["alice"] = 4, ["bob"] = 1, ["carl"] = 2 });
        var result = await ResolveAsync(new(AssignmentPolicy.BestAvailable, ["g-a", "g-b"]), load);
        Assert.Equal("bob", result.Assignee);
    }

    [Fact]
    public async Task Best_available_ties_go_to_the_lowest_user_id()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.BestAvailable, ["g-b"]));
        Assert.Equal("bob", result.Assignee); // bob and carl both have 0 open tasks
    }

    [Fact]
    public async Task Nobody_who_can_review_blocks_the_task_instead_of_approving_it()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.RoundRobin, ["g-a"]), approvers: []);
        Assert.True(result.Blocked);
        Assert.Null(result.Assignee);
    }

    [Theory]
    [InlineData(AssignmentPolicy.Bucket)]
    [InlineData(AssignmentPolicy.Specific)]
    public async Task A_pool_with_nobody_in_its_groups_blocks_the_task(AssignmentPolicy policy)
    {
        // For example every member left, or the group was deleted: nobody could ever claim it.
        var result = await ResolveAsync(new(policy, ["g-empty"]));
        Assert.True(result.Blocked);
    }
}
