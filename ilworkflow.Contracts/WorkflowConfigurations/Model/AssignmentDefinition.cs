using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>Who receives a stage's task.</summary>
/// <param name="Policy">
/// Pool: Bucket - every member sees the task and one claims it (a single member gets it directly).
/// Individual: Specific - one owner; RoundRobin - members in list order, one after another, then from the start again;
/// BestAvailable - the member with the fewest open tasks right now (across all workflows).
/// The chosen member owns the task; the other members see it only after the owner releases it.
/// </param>
/// <param name="Members">User IDs. Each needs the Approver role.</param>
/// <param name="Rules">
/// Specific only, optional. Checked in order against the ticket attributes; the first match assigns the task to its
/// <c>assign_to</c>. When no rule matches, the task goes to the members as a pool (Bucket).
/// </param>
public sealed record AssignmentDefinition(
    AssignmentPolicy Policy,
    string[] Members,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AssignmentRule[]? Rules = null);

public enum AssignmentPolicy { Bucket, Specific, RoundRobin, BestAvailable }

/// <summary>When every condition matches, the task is assigned to <paramref name="AssignTo"/> (a user ID with the Approver role).</summary>
public sealed record AssignmentRule(Condition[] Conditions, string AssignTo);
