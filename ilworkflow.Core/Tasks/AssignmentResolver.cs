using System.Text.Json;

namespace IlWorkflow.Core.Tasks;

/// <summary>Answers whether a user has a role (Infrastructure reads Elsa Identity).</summary>
public interface IApproverDirectory
{
    Task<bool> HasRoleAsync(string id, string role, CancellationToken ct);
}

/// <summary>How many tasks a user has. Infrastructure counts them with Elsa's own task query.</summary>
public interface IAssignmentLoad
{
    /// <summary>Tasks the user is working on now (assigned and not finished), across all workflows.</summary>
    Task<int> CountOpenTasksAsync(string userId, CancellationToken ct);

    /// <summary>How many review tasks Elsa has created so far for this stage of this workflow (all versions).</summary>
    Task<int> CountStageTasksAsync(string workflowDefinitionId, string stageKey, CancellationToken ct);
}

/// <param name="Candidates">Users who may see and claim the task.</param>
/// <param name="Assignee">The owner, when one is known up front.</param>
/// <param name="Blocked">No eligible user: the task waits for a supervisor to assign it.</param>
public sealed record ResolvedAssignment(string[] Candidates, string? Assignee, bool Blocked);

/// <summary>
/// Decides who receives a stage's task. Elsa then owns everything after that:
/// claiming, ownership, reassignment and completion.
/// <para>
/// Every policy first keeps only members who still have the Approver role; nobody left = Blocked
/// (no candidates, no owner, a supervisor assigns it). Then:
/// </para>
/// <list type="bullet">
/// <item><b>Bucket</b> (pool): all eligible members are candidates and one claims the task. A single eligible member is assigned directly.</item>
/// <item><b>Specific</b>: the one configured member is the owner, or Blocked if they lost the role. With rules, the first rule
/// matching the ticket attributes assigns the task to its <c>assign_to</c>; when none matches, the members get it as a pool.</item>
/// <item><b>RoundRobin</b>: members in list order, then from the start again. The turn is the number of tasks Elsa has
/// already created for this stage (<see cref="IAssignmentLoad.CountStageTasksAsync"/>), so nothing is stored by us.
/// A member without the role is skipped and the next member takes that turn.</item>
/// <item><b>BestAvailable</b>: the member with the fewest open tasks (<see cref="IAssignmentLoad.CountOpenTasksAsync"/>);
/// ties go to the earlier member in the list.</item>
/// </list>
/// <para>
/// With RoundRobin and BestAvailable the chosen member is the assignee and every eligible member is a candidate. While the
/// task is assigned only the owner has it in their lists (Elsa's "available" list leaves out assigned tasks); once it
/// is released, Elsa offers it to all candidates and any of them can claim it, like a pool. A release does not change a
/// turn: RoundRobin counts created tasks, BestAvailable counts the claimer's open tasks.
/// Counts change only once Elsa saves the new task: two tickets reaching a stage at the same instant can
/// pick the same member (accepted trade-off). Validation (2+ members, Specific = 1) is in WorkflowConfigurationValidator.
/// </para>
/// </summary>
public sealed class AssignmentResolver(IApproverDirectory users, IAssignmentLoad load)
{
    /// <param name="attributes">The ticket attributes, for assignment rules.</param>
    /// <param name="workflowDefinitionId">With <paramref name="stageKey"/>, identifies the stage whose turn round robin takes.</param>
    public async Task<ResolvedAssignment> ResolveAsync(AssignmentDefinition assignment, JsonElement attributes, string workflowDefinitionId,
        string stageKey, CancellationToken ct)
    {
        // Only members who still have the Approver role are eligible.
        var eligible = new List<string>();
        foreach (var member in assignment.Members)
            if (await users.HasRoleAsync(member, WorkflowConfigurationValidator.ApproverRole, ct))
                eligible.Add(member);

        if (assignment.Policy == AssignmentPolicy.Specific && assignment.Rules is { Length: > 0 } rules)
        {
            // First matching rule whose user is still an approver owns the task; the members stay candidates for a release.
            foreach (var rule in rules)
                if (RuleEvaluator.Matches(rule.Conditions, attributes) && await users.HasRoleAsync(rule.AssignTo, WorkflowConfigurationValidator.ApproverRole, ct))
                    return new([.. eligible.Prepend(rule.AssignTo).Distinct()], rule.AssignTo, false);

            // No rule matched: the members share it as a pool.
            return eligible.Count == 0 ? Blocked() : Pool(eligible);
        }

        if (eligible.Count == 0)
            return Blocked();

        if (assignment.Policy == AssignmentPolicy.Specific)
        {
            var owner = assignment.Members[0];
            return eligible.Contains(owner) ? Individual(eligible, owner) : Blocked();
        }

        if (assignment.Policy == AssignmentPolicy.RoundRobin)
        {
            // Strict rotation over the configured list. The turn is the number of tasks Elsa has already created for this
            // stage: 0 -> first member, 1 -> second, ... then back to the first. No storage of our own.
            // A member who lost the Approver role is skipped and the next member in the list takes that turn.
            var members = assignment.Members;
            var start = await load.CountStageTasksAsync(workflowDefinitionId, stageKey, ct) % members.Length;
            var chosen = Enumerable.Range(0, members.Length).Select(i => members[(start + i) % members.Length]).First(eligible.Contains);
            return Individual(eligible, chosen);
        }

        if (assignment.Policy == AssignmentPolicy.BestAvailable)
        {
            // Fewest open tasks wins; ties go to the first member in the list.
            string? chosen = null;
            var fewest = int.MaxValue;
            foreach (var member in eligible)
            {
                var count = await load.CountOpenTasksAsync(member, ct);
                if (count < fewest) (chosen, fewest) = (member, count);
            }
            return Individual(eligible, chosen!);
        }

        return Pool(eligible);
    }

    // Bucket: everyone eligible may claim it. With a single member there is nothing to claim, so assign directly.
    private static ResolvedAssignment Pool(List<string> eligible) => new([.. eligible], eligible.Count == 1 ? eligible[0] : null, false);

    // The chosen member owns the task; the other eligible members are candidates so a released task returns to all of them.
    private static ResolvedAssignment Individual(List<string> eligible, string chosen) => new([.. eligible], chosen, false);

    // Never treat "nobody can approve" as an approval: the task stays open until a supervisor assigns it.
    private static ResolvedAssignment Blocked() => new([], null, true);
}
