namespace IlWorkflow.Core.Tasks;

/// <summary>Answers whether a user has a role (Infrastructure reads Elsa Identity).</summary>
public interface IApproverDirectory
{
    Task<bool> HasRoleAsync(string id, string role, CancellationToken ct);
}

/// <summary>How many tasks a user has. Infrastructure counts them with Elsa's own task query.</summary>
public interface IAssignmentLoad
{
    /// <param name="openOnly">true: tasks the user is working on now. false: every task ever assigned to the user.</param>
    Task<int> CountAsync(string userId, bool openOnly, CancellationToken ct);
}

/// <summary>Hands out turns for strict round robin: 0, 1, 2, ... per rotation key, never the same number twice.</summary>
public interface IRoundRobinCursor
{
    Task<long> NextTurnAsync(string rotationKey, CancellationToken ct);
}

/// <param name="Candidates">Users who may see and claim the task.</param>
/// <param name="Assignee">The owner, when one is known up front.</param>
/// <param name="Blocked">No eligible user: the task waits for a supervisor to assign it.</param>
public sealed record ResolvedAssignment(string[] Candidates, string? Assignee, bool Blocked);

/// <summary>
/// Decides who receives a stage's task. Elsa then owns everything after that:
/// claiming, ownership, reassignment and completion.
/// </summary>
public sealed class AssignmentResolver(IApproverDirectory users, IAssignmentLoad load, IRoundRobinCursor cursor)
{
    /// <param name="rotationKey">Identifies the stage for round robin (workflow definition + stage key).</param>
    public async Task<ResolvedAssignment> ResolveAsync(AssignmentDefinition assignment, string rotationKey, CancellationToken ct)
    {
        // Only members who still have the Approver role are eligible.
        var eligible = new List<string>();
        foreach (var member in assignment.Members)
            if (await users.HasRoleAsync(member, WorkflowConfigurationValidator.ApproverRole, ct))
                eligible.Add(member);

        if (eligible.Count == 0)
            return Blocked();

        if (assignment.Policy == AssignmentPolicy.Specific)
        {
            var owner = assignment.Members[0];
            return eligible.Contains(owner) ? new([.. eligible], owner, false) : Blocked();
        }

        if (assignment.Policy == AssignmentPolicy.RoundRobin)
        {
            // Strict rotation over the configured list: turn 0 -> first member, 1 -> second, ... then back to the first.
            // A member who lost the Approver role is skipped and the next member in the list takes that turn.
            var members = assignment.Members;
            var start = (int)(await cursor.NextTurnAsync(rotationKey, ct) % members.Length);
            var chosen = Enumerable.Range(0, members.Length).Select(i => members[(start + i) % members.Length]).First(eligible.Contains);
            return new([chosen], chosen, false);
        }

        if (assignment.Policy is AssignmentPolicy.BestAvailable or AssignmentPolicy.LeastLoaded)
        {
            // Fewest tasks wins (all-time for BestAvailable, open for LeastLoaded); ties go to the first member in the list.
            var openOnly = assignment.Policy == AssignmentPolicy.LeastLoaded;
            string? chosen = null;
            var fewest = int.MaxValue;
            foreach (var member in eligible)
            {
                var count = await load.CountAsync(member, openOnly, ct);
                if (count < fewest) (chosen, fewest) = (member, count);
            }
            return new([chosen!], chosen, false);
        }

        // Bucket: everyone eligible may claim it. With a single member there is nothing to claim, so assign directly.
        var assignee = eligible.Count == 1 ? eligible[0] : null;
        return new([.. eligible], assignee, false);
    }

    // Never treat "nobody can approve" as an approval: the task stays open until a supervisor assigns it.
    private static ResolvedAssignment Blocked() => new([], null, true);
}
