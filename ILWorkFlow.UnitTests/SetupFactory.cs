using System.Text.Json;

namespace ILWorkFlow.UnitTests;

/// <summary>Small helpers that build workflow setups for the tests, so each test shows only what it is about.</summary>
public static class SetupFactory
{
    public static StageAction Action(string key, DestinationKind kind, string? stage = null, bool reason = false, RouteRule[]? rules = null) =>
        new(key, null, kind, stage is null ? null : [stage], reason, rules);

    /// <summary>A button that opens several stages in parallel.</summary>
    public static StageAction Fork(string key, params string[] stages) => new(key, null, DestinationKind.Stage, stages);

    public static StageDefinition Stage(string key, string[] groups, StageAction[] actions, AssignmentPolicy policy = AssignmentPolicy.Bucket,
        JoinMode? join = null, AssignmentRule[]? rules = null) =>
        new(key, key + " review", null, new AssignmentDefinition(policy, groups, rules), actions, join);

    /// <summary>One condition, for example When("amount", ConditionOperator.GreaterThan, 5000).</summary>
    public static Condition When(string attribute, ConditionOperator op, object value, int? orGroup = null) =>
        new(attribute, op, JsonSerializer.SerializeToElement(value), orGroup);

    /// <summary>Ticket attributes as Elsa stores them, from an anonymous object.</summary>
    public static JsonElement Attributes(object values) => JsonSerializer.SerializeToElement(values);

    /// <summary>The attributes the test workflows declare.</summary>
    public static readonly AttributeDefinition[] TestAttributes =
    [
        new("amount", AttributeType.Number, Required: true), new("urgent", AttributeType.Boolean),
        new("region", AttributeType.String), new("due", AttributeType.Date)
    ];

    /// <summary>A -> B -> End. A can also reject to a correction.</summary>
    public static WorkflowSetup TwoStages() => new("A",
    [
        Stage("A", ["g-alice"], [Action("APPROVE", DestinationKind.Stage, "B"), Action("REJECT", DestinationKind.Correction, "A", reason: true)]),
        Stage("B", ["g-bob"], [Action("APPROVE", DestinationKind.End), Action("REJECT", DestinationKind.End, reason: true)])
    ], Attributes: TestAttributes);
}

/// <summary>Stands in for Elsa Identity: only the listed users' roles grant user-tasks:claim and complete (reviewers).</summary>
public sealed class FakeDirectory(params string[] canComplete) : ITaskPermissions
{
    public Task<bool> CanReviewTasksAsync(string userId, CancellationToken ct) => Task.FromResult(canComplete.Contains(userId));

    public Task<IReadOnlyList<string>> ReviewersAsync(IReadOnlyCollection<string> userIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>(userIds.Where(canComplete.Contains).ToList());
}

/// <summary>Stands in for our group tables: group id -> user ids. Groups not listed do not exist.</summary>
public sealed class FakeGroups : Dictionary<string, string[]>, IMemberGroups
{
    public Task<string[]> MembersAsync(IEnumerable<string> groupIds, CancellationToken ct) =>
        Task.FromResult(groupIds.SelectMany(id => TryGetValue(id, out var users) ? users : []).Distinct().Order(StringComparer.Ordinal).ToArray());

    public Task<string[]> UnknownAsync(IEnumerable<string> groupIds, CancellationToken ct) =>
        Task.FromResult(groupIds.Where(id => !ContainsKey(id)).ToArray());
}

/// <summary>Stands in for Elsa's task query: fixed open-task counts per user (users not listed have none).</summary>
public sealed class FakeLoad(Dictionary<string, int>? openTasks = null) : IAssignmentLoad
{
    /// <summary>Review tasks Elsa has created for the stage so far; a test raises it after each assignment, as Elsa would.</summary>
    public int StageTasks { get; set; }

    public Task<IReadOnlyDictionary<string, int>> CountOpenTasksAsync(IReadOnlyCollection<string> userIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, int>>(openTasks ?? []);

    public Task<int> CountStageTasksAsync(string workflowDefinitionId, string stageKey, CancellationToken ct) => Task.FromResult(StageTasks);
}
