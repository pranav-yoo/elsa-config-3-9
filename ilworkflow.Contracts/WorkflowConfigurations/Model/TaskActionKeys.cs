namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>
/// RESUBMIT is the only button on a correction task and is reserved.
/// Every other stage is free to define its own action keys (for example APPROVE, REJECT or REFER_UW).
/// </summary>
public static class TaskActionKeys
{
    public const string Resubmit = "RESUBMIT";
}
