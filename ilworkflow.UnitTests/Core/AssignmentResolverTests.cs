namespace IlWorkflow.UnitTests.Core;

public class AssignmentResolverTests
{
    private static Task<ResolvedAssignment> ResolveAsync(AssignmentDefinition assignment, params string[] approvers) =>
        new AssignmentResolver(new FakeDirectory(approvers), new FakeLoad()).ResolveAsync(assignment, "wf", "A", CancellationToken.None);

    private static Task<ResolvedAssignment> ResolveAsync(AssignmentDefinition assignment, Dictionary<string, (int Open, int Ever)> counts, params string[] approvers) =>
        new AssignmentResolver(new FakeDirectory(approvers), new FakeLoad(counts)).ResolveAsync(assignment, "wf", "A", CancellationToken.None);

    [Fact]
    public async Task A_bucket_with_several_members_waits_for_a_claim()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.Bucket, ["a", "b"]), "a", "b");
        Assert.Equal(["a", "b"], result.Candidates);
        Assert.Null(result.Assignee);
        Assert.False(result.Blocked);
    }

    [Fact]
    public async Task A_bucket_with_one_member_is_assigned_directly()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.Bucket, ["a"]), "a");
        Assert.Equal("a", result.Assignee);
    }

    [Fact]
    public async Task Members_who_lost_the_approver_role_are_skipped()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.Bucket, ["a", "b"]), "b");
        Assert.Equal(["b"], result.Candidates);
        Assert.Equal("b", result.Assignee);
    }

    [Fact]
    public async Task A_specific_assignment_goes_to_its_owner()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.Specific, ["b"]), "a", "b");
        Assert.Equal("b", result.Assignee);
        Assert.False(result.Blocked);
    }

    [Fact]
    public async Task A_specific_assignment_goes_to_its_only_member()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.Specific, ["a"]), "a");
        Assert.Equal("a", result.Assignee);
    }

    [Fact]
    public async Task A_specific_owner_without_the_role_blocks_the_task()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.Specific, ["b"]), "a");
        Assert.True(result.Blocked);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public async Task Nobody_eligible_blocks_the_task_instead_of_approving_it()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.Bucket, ["a"]));
        Assert.True(result.Blocked);
        Assert.Null(result.Assignee);
    }

    [Fact]
    public async Task Best_available_picks_the_member_assigned_the_fewest_tasks_overall()
    {
        var counts = new Dictionary<string, (int Open, int Ever)> { ["a"] = (0, 5), ["b"] = (3, 2), ["c"] = (0, 4) };
        var result = await ResolveAsync(new(AssignmentPolicy.BestAvailable, ["a", "b", "c"]), counts, "a", "b", "c");
        Assert.Equal("b", result.Assignee);
        Assert.Equal(["b"], result.Candidates); // only the chosen member sees the task
    }

    [Fact]
    public async Task Least_loaded_picks_the_member_with_the_fewest_open_tasks()
    {
        var counts = new Dictionary<string, (int Open, int Ever)> { ["a"] = (0, 5), ["b"] = (3, 2), ["c"] = (1, 4) };
        var result = await ResolveAsync(new(AssignmentPolicy.LeastLoaded, ["a", "b", "c"]), counts, "a", "b", "c");
        Assert.Equal("a", result.Assignee);
    }

    [Fact]
    public async Task Ties_go_to_the_first_member_in_the_list()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.BestAvailable, ["b", "a"]), "a", "b");
        Assert.Equal("b", result.Assignee);
    }

    [Fact]
    public async Task Members_without_the_role_are_never_picked()
    {
        var counts = new Dictionary<string, (int Open, int Ever)> { ["a"] = (9, 9), ["b"] = (0, 0) };
        var result = await ResolveAsync(new(AssignmentPolicy.LeastLoaded, ["a", "b"]), counts, "a");
        Assert.Equal("a", result.Assignee);
    }

    [Fact]
    public async Task Round_robin_with_nobody_eligible_blocks_the_task()
    {
        var result = await ResolveAsync(new(AssignmentPolicy.RoundRobin, ["a", "b"]));
        Assert.True(result.Blocked);
    }

    private static async Task<string?[]> RotateAsync(AssignmentDefinition assignment, int tickets, Dictionary<string, (int Open, int Ever)>? counts, params string[] approvers)
    {
        var load = new FakeLoad(counts);
        var resolver = new AssignmentResolver(new FakeDirectory(approvers), load);
        var owners = new string?[tickets];
        for (var i = 0; i < tickets; i++)
        {
            owners[i] = (await resolver.ResolveAsync(assignment, "wf", "A", CancellationToken.None)).Assignee;
            load.StageTasks++; // Elsa has now created this ticket's task
        }
        return owners;
    }

    [Fact]
    public async Task Round_robin_assigns_members_one_after_another_and_loops()
    {
        var owners = await RotateAsync(new(AssignmentPolicy.RoundRobin, ["a", "b", "c"]), 7, null, "a", "b", "c");
        Assert.Equal(["a", "b", "c", "a", "b", "c", "a"], owners);
    }

    [Fact]
    public async Task Round_robin_ignores_task_counts()
    {
        var counts = new Dictionary<string, (int Open, int Ever)> { ["a"] = (50, 99), ["b"] = (0, 0) };
        var owners = await RotateAsync(new(AssignmentPolicy.RoundRobin, ["a", "b"]), 4, counts, "a", "b");
        Assert.Equal(["a", "b", "a", "b"], owners);
    }

    [Fact]
    public async Task Round_robin_skips_a_member_without_the_role()
    {
        var owners = await RotateAsync(new(AssignmentPolicy.RoundRobin, ["a", "b", "c"]), 3, null, "a", "c");
        Assert.Equal(["a", "c", "c"], owners); // b's turn passes to the next member, c
    }
}
