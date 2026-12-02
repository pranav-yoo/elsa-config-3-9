using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>Who receives a stage's task. Always groups (member group ids), never single users.</summary>
/// <param name="Policy">
/// Bucket: the groups' members see the task and one of them claims it.
/// Specific: the first matching rule gives the task to its one group; without a match the stage groups get it.
/// RoundRobin: the members of all the groups together (sorted by user id) take turns; BestAvailable: the member with the
/// fewest open tasks. Both assign one person directly; if that person releases it, the groups can claim it.
/// </param>
/// <param name="Groups">Member group ids whose members review this stage.</param>
/// <param name="Rules">Specific only, optional. Checked in order against the ticket attributes.</param>
public sealed record AssignmentDefinition(
    AssignmentPolicy Policy,
    string[] Groups,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AssignmentRule[]? Rules = null);

public enum AssignmentPolicy { Bucket, Specific, RoundRobin, BestAvailable }

/// <summary>When every condition matches, the task goes to the group <paramref name="AssignTo"/> (a member group id).</summary>
public sealed record AssignmentRule(Condition[] Conditions, string AssignTo);
