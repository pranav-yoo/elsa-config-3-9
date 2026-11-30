namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>Who receives a stage's task.</summary>
/// <param name="Policy">
/// Pool: Bucket - every member sees the task and one claims it (a single member gets it directly).
/// Individual: Specific - exactly one member owns it; RoundRobin - members in list order, one after another, then from the start again;
/// BestAvailable - the member who has been assigned the fewest tasks overall; LeastLoaded - the member with the fewest open tasks.
/// The chosen member is the only one who sees the task.
/// </param>
/// <param name="Members">User IDs. Each needs the Approver role.</param>
public sealed record AssignmentDefinition(AssignmentPolicy Policy, string[] Members);

public enum AssignmentPolicy { Bucket, Specific, RoundRobin, LeastLoaded, BestAvailable }
