using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>Who receives a stage's task: member groups, plus (Specific only) a rule's assign_to user from those groups.</summary>
/// <param name="Policy">
/// Bucket: the groups' members see the task and one of them claims it.
/// Specific: the first matching rule assigns the task to its user (one of the stage groups' members); without a match
/// the stage groups share it.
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

/// <summary>When every condition matches, the task is assigned to <paramref name="AssignTo"/>: a user id, who must be a member of the stage's groups.</summary>
public sealed record AssignmentRule(Condition[] Conditions, string AssignTo);
