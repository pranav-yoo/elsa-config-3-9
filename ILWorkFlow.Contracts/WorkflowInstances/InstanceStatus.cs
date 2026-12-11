namespace ILWorkFlow.Contracts.WorkflowInstances;

public static class InstanceStatus
{
    public const string Draft = "DRAFT", Open = "OPEN", Completed = "COMPLETED", Cancelled = "CANCELLED";
}

/// <summary>Whether a step's Elsa call (start or task completion) went through. Our data commits first, then Elsa is called.</summary>
public static class SyncStatus
{
    public const string NotNeeded = "NOT_NEEDED", Pending = "PENDING", Done = "DONE", Failed = "FAILED";
}
