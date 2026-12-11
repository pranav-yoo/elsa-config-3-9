namespace ILWorkFlow.Core.WorkflowInstances;

/// <summary>
/// Database row (il_workflow.workflow_instances): a workflow instance, our record of one request from its first draft.
/// Named ...Record so it never clashes with Elsa's own WorkflowInstance. Data columns hold the API's snake_case JSON:
/// a list of sections with attribute_key/attribute_value pairs.
/// </summary>
public sealed class WorkflowInstanceRecord
{
    public long InstanceNumber { get; set; }
    public string TenantId { get; set; } = "";
    /// <summary>Null while DRAFT: the Elsa instance starts on the first submit.</summary>
    public string? ElsaInstanceId { get; set; }
    public string WorkflowDefinitionId { get; set; } = "";
    public int WorkflowVersion { get; set; }
    /// <summary>The exact Elsa definition version the instance starts on, pinned when the instance is created.</summary>
    public string DefinitionVersionId { get; set; } = "";
    public int AttributeConfigVersion { get; set; }
    public string Status { get; set; } = InstanceStatus.Draft;
    /// <summary>Open stages, comma-separated when a fork has several; "CORRECTION" while back with the requester.</summary>
    public string? CurrentStageKey { get; set; }
    public string CurrentData { get; set; } = "[]";
    /// <summary>Unsubmitted changes of the current holder; cleared by Submit.</summary>
    public string? DraftData { get; set; }
    /// <summary>Optimistic lock: every write adds one, and a save must send the value it read.</summary>
    public int RowVersion { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public static class InstanceStatus
{
    public const string Draft = "DRAFT", Open = "OPEN", Completed = "COMPLETED", Cancelled = "CANCELLED";
}

/// <summary>Database row (il_workflow.stage_submissions): one Submit or Action, the audit of who did what.</summary>
public sealed class StageSubmission
{
    public long Id { get; set; }
    public long InstanceNumber { get; set; }
    /// <summary>The stage the step was taken at; null for the requester's first submit.</summary>
    public string? SubmissionStageKey { get; set; }
    /// <summary>Where the instance went (several stages after a fork); null when it did not move.</summary>
    public string[]? NextStageKeys { get; set; }
    /// <summary>SUBMIT, or the action key pressed.</summary>
    public string SubmissionAction { get; set; } = "";
    public string? SubmissionRemark { get; set; }
    public string SubmittedBy { get; set; } = "";
    public string? SubmittedByGroup { get; set; }
    /// <summary>The instance's whole current_data after this step.</summary>
    public string SubmittedPayload { get; set; } = "[]";
    /// <summary>Filled in later by the backend; null until then.</summary>
    public string? FieldDiffs { get; set; }
    public string ElsaSyncStatus { get; set; } = SyncStatus.NotNeeded;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Whether a step's Elsa call (start or task completion) went through. Our data commits first, then Elsa is called.</summary>
public static class SyncStatus
{
    public const string NotNeeded = "NOT_NEEDED", Pending = "PENDING", Done = "DONE", Failed = "FAILED";
}

/// <summary>Database row (il_workflow.instance_search_index): one searchable attribute's value.</summary>
public sealed class InstanceSearchRow
{
    public long InstanceNumber { get; set; }
    public string WorkflowDefinitionId { get; set; } = "";
    public string AttrKey { get; set; } = "";
    public string ValText { get; set; } = "";
    public decimal? ValNum { get; set; }
    public DateTimeOffset? ValDateTime { get; set; }
    public DateOnly? ValDate { get; set; }
    public TimeOnly? ValTime { get; set; }
}
