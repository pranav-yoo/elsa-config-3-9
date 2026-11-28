namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>Who receives a stage's task.</summary>
/// <param name="Policy">Bucket: every member sees it and one claims it (a single member gets it directly). Specific: exactly one member owns it.</param>
/// <param name="Members">User IDs. Each needs the Approver role.</param>
public sealed record AssignmentDefinition(AssignmentPolicy Policy, string[] Members);

public enum AssignmentPolicy { Bucket, Specific }
