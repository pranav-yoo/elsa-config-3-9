using System.Text.Json;

namespace ILWorkFlow.Core.Tasks;

/// <summary>What a user may do with tasks, from the permissions of their Elsa role (Infrastructure reads Elsa Identity).</summary>
public interface ITaskPermissions
{
    /// <summary>True when the user's role grants user-tasks:claim and user-tasks:complete: a reviewer (Agent, Configurator).
    /// A Requester completes only their own corrections, so complete alone is not enough.</summary>
    Task<bool> CanReviewTasksAsync(string userId, CancellationToken ct);
}

/// <summary>Our member groups (Infrastructure reads the group tables). Deleted groups count as unknown and empty.</summary>
public interface IMemberGroups
{
    /// <summary>The users in these groups together: no duplicates, sorted by user id.</summary>
    Task<string[]> MembersAsync(IEnumerable<string> groupIds, CancellationToken ct);

    /// <summary>The ids that are not an existing (non-deleted) group.</summary>
    Task<string[]> UnknownAsync(IEnumerable<string> groupIds, CancellationToken ct);
}

/// <summary>How many tasks a user has. Infrastructure counts them with Elsa's own task query.</summary>
public interface IAssignmentLoad
{
    /// <summary>Tasks the user is working on now (assigned and not finished), across all workflows.</summary>
    Task<int> CountOpenTasksAsync(string userId, CancellationToken ct);

    /// <summary>How many review tasks Elsa has created so far for this stage of this workflow (all versions).</summary>
    Task<int> CountStageTasksAsync(string workflowDefinitionId, string stageKey, CancellationToken ct);
}

/// <param name="Groups">Groups whose members may claim the task (Elsa checks membership live, when they open their list).</param>
/// <param name="Assignee">The user who owns the task from the start, when the policy picks one.</param>
/// <param name="Blocked">Nobody can review it: the task waits for a supervisor to assign it.</param>
public sealed record ResolvedAssignment(string[] Groups, string? Assignee, bool Blocked);

/// <summary>
/// Decides who receives a stage's task. After that Elsa does everything: claiming, releasing, reassigning, completing.
/// <list type="bullet">
/// <item><b>Bucket</b>: the stage groups get the task and one member claims it (blocked if the groups are empty).</item>
/// <item><b>Specific</b>: the first rule that matches the ticket assigns it to that rule's user (who must be in the stage
/// groups and have the user-tasks:claim and user-tasks:complete permissions); no match, or that user left the groups = the stage groups share it.</item>
/// <item><b>RoundRobin</b>: all members of the stage groups (sorted by id) take turns. The turn number is how many tasks
/// Elsa has already created for this stage, so we store nothing.</item>
/// <item><b>BestAvailable</b>: the member with the fewest open tasks; ties go to the lowest user id.</item>
/// </list>
/// RoundRobin, BestAvailable and a Specific rule assign one person directly, so they only pick members with the user-tasks:complete
/// permission (a person without it could never complete the task). The groups stay candidates, so a released task goes back to them.
/// </summary>
public sealed class AssignmentResolver(IMemberGroups groups, ITaskPermissions users, IAssignmentLoad load)
{
    /// <param name="attributes">The ticket attributes, for the Specific rules.</param>
    /// <param name="workflowDefinitionId">With <paramref name="stageKey"/>, identifies the stage whose turn round robin takes.</param>
    public async Task<ResolvedAssignment> ResolveAsync(AssignmentDefinition assignment, JsonElement attributes, string workflowDefinitionId,
        string stageKey, CancellationToken ct)
    {
        switch (assignment.Policy)
        {
            case AssignmentPolicy.Specific:
                // The first matching rule assigns the task to its user, if they are still a reviewer of this stage.
                var rule = assignment.Rules?.FirstOrDefault(rule => RuleEvaluator.Matches(rule.Conditions, attributes));
                if (rule is not null && await IsReviewerAsync(rule.AssignTo, assignment.Groups, ct))
                    return new(assignment.Groups, rule.AssignTo, false);
                return await PoolAsync(assignment.Groups, ct);

            case AssignmentPolicy.RoundRobin:
            case AssignmentPolicy.BestAvailable:
                var reviewers = await ReviewersAsync(assignment.Groups, ct);
                if (reviewers.Count == 0)
                    return new([], null, true); // never treat "nobody can review" as an approval

                var chosen = assignment.Policy == AssignmentPolicy.RoundRobin
                    ? reviewers[await load.CountStageTasksAsync(workflowDefinitionId, stageKey, ct) % reviewers.Count]
                    : await FewestOpenTasksAsync(reviewers, ct);
                return new(assignment.Groups, chosen, false);

            default: // Bucket
                return await PoolAsync(assignment.Groups, ct);
        }
    }

    // The groups share the task. If they have nobody in them (everyone left, or the group was deleted), nobody could
    // ever claim it, so it is blocked and waits for a supervisor instead.
    private async Task<ResolvedAssignment> PoolAsync(string[] groupIds, CancellationToken ct) =>
        (await groups.MembersAsync(groupIds, ct)).Length == 0 ? new([], null, true) : new(groupIds, null, false);

    // In one of the groups and has the user-tasks:claim and user-tasks:complete permissions (it may have changed since the configuration was saved).
    private async Task<bool> IsReviewerAsync(string user, string[] groupIds, CancellationToken ct) =>
        (await groups.MembersAsync(groupIds, ct)).Contains(user) && await users.CanReviewTasksAsync(user, ct);

    // The members of the groups who have the user-tasks:claim and user-tasks:complete permissions, sorted by user id.
    private async Task<List<string>> ReviewersAsync(string[] groupIds, CancellationToken ct)
    {
        var reviewers = new List<string>();
        foreach (var user in await groups.MembersAsync(groupIds, ct))
            if (await users.CanReviewTasksAsync(user, ct))
                reviewers.Add(user);
        return reviewers;
    }

    // The list is sorted by id and only a strictly smaller count wins, so ties go to the lowest id.
    private async Task<string> FewestOpenTasksAsync(List<string> reviewers, CancellationToken ct)
    {
        var chosen = reviewers[0];
        var fewest = int.MaxValue;
        foreach (var user in reviewers)
        {
            var count = await load.CountOpenTasksAsync(user, ct);
            if (count < fewest) (chosen, fewest) = (user, count);
        }
        return chosen;
    }
}
