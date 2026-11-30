namespace IlWorkflow.UnitTests;

/// <summary>Small helpers that build workflow setups for the tests, so each test shows only what it is about.</summary>
public static class SetupFactory
{
    public static StageAction Action(string key, DestinationKind kind, string? stage = null, bool reason = false) =>
        new(key, null, [new Destination(kind, stage)], reason);

    /// <summary>A button that opens several stages in parallel.</summary>
    public static StageAction Fork(string key, params string[] stages) =>
        new(key, null, stages.Select(stage => new Destination(DestinationKind.Stage, stage)).ToArray());

    public static StageDefinition Stage(string key, string[] members, StageAction[] actions, AssignmentPolicy policy = AssignmentPolicy.Bucket,
        JoinMode? join = null) =>
        new(key, key + " review", new AssignmentDefinition(policy, members), actions, join);

    /// <summary>A -> B -> End. A can also reject to a correction.</summary>
    public static WorkflowSetup TwoStages() => new("Expense", "A",
    [
        Stage("A", ["alice"], [Action("APPROVE", DestinationKind.Stage, "B"), Action("REJECT", DestinationKind.Correction, "A", reason: true)]),
        Stage("B", ["bob"], [Action("APPROVE", DestinationKind.End), Action("REJECT", DestinationKind.End, reason: true)])
    ]);
}

/// <summary>Stands in for Elsa Identity: only the listed users have the Approver role.</summary>
public sealed class FakeDirectory(params string[] approvers) : IApproverDirectory
{
    public Task<bool> HasRoleAsync(string id, string role, CancellationToken ct) =>
        Task.FromResult(role == WorkflowConfigurationValidator.ApproverRole ? approvers.Contains(id) : role == WorkflowSetup.SupervisorRole && id == "sam");
}

/// <summary>Stands in for Elsa's task query: fixed open and all-time counts per user (users not listed have none).</summary>
public sealed class FakeLoad(Dictionary<string, (int Open, int Ever)>? counts = null) : IAssignmentLoad
{
    public Task<int> CountAsync(string userId, bool openOnly, CancellationToken ct) =>
        Task.FromResult(counts is not null && counts.TryGetValue(userId, out var c) ? (openOnly ? c.Open : c.Ever) : 0);
}

/// <summary>Stands in for the round-robin cursor table: hands out 0, 1, 2, ... per key.</summary>
public sealed class FakeCursor : IRoundRobinCursor
{
    private readonly Dictionary<string, long> _next = [];
    public Task<long> NextTurnAsync(string rotationKey, CancellationToken ct)
    {
        var turn = _next.GetValueOrDefault(rotationKey);
        _next[rotationKey] = turn + 1;
        return Task.FromResult(turn);
    }
}
