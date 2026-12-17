using System.Text.Json;

namespace ILWorkFlow.Contracts.WorkflowInstances;

/// <summary>A workflow instance's data, laid out like its attribute configuration: sections, their sub-sections, and in each
/// the attributes as key/value pairs. Stored as sent in workflow_instances.current_data and draft_data.</summary>
public sealed record InstanceSection(string? SectionCode, IReadOnlyList<InstanceAttribute>? Attributes, IReadOnlyList<InstanceSubSection>? SubSection = null);

public sealed record InstanceSubSection(string? SubSectionCode, IReadOnlyList<InstanceAttribute>? Attributes);

/// <param name="AttributeValue">Any JSON value; null or an empty string counts as not filled in.</param>
public sealed record InstanceAttribute(string AttributeKey, JsonElement? AttributeValue);

/// <summary>Body of POST .../workflow-instances/save. save_type: DRAFT (keep unsubmitted changes, no checks) or SUBMIT (commit them).
/// A new instance names workflow_definition_id; every later save names instance_number and the row_version it last read.</summary>
public sealed record SaveInstanceRequest(string? SaveType, string? WorkflowDefinitionId, string? InstanceNumber, int? RowVersion, IReadOnlyList<InstanceSection>? Data);

/// <summary>Body of POST .../workflow-instances/get.</summary>
public sealed record GetInstanceRequest(string InstanceNumber);

/// <summary>Body of POST .../instance-management/actions. No data: the action uses the submitted data.</summary>
/// <param name="Remark">Sent to the task as its reason; required when the action requires a reason.</param>
public sealed record InstanceActionRequest(string InstanceNumber, string ActionKey, string? Remark, int RowVersion);

/// <summary>A workflow instance. status: DRAFT, OPEN, COMPLETED or CANCELLED. Send row_version back with the next save.</summary>
public sealed record WorkflowInstanceResponse(
    string InstanceNumber,
    string WorkflowDefinitionId,
    int WorkflowVersion,
    int AttributeConfigVersion,
    string? ElsaInstanceId,
    string Status,
    string? CurrentStageKey,
    IReadOnlyList<InstanceSection> CurrentData,
    IReadOnlyList<InstanceSection>? DraftData,
    int RowVersion,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>One condition on a searchable attribute. operator: eq, gt, gte, lt, lte or contains. A number value compares
/// numbers; a string value compares text (eq, contains) or, for gt/gte/lt/lte, a date (yyyy-MM-dd), date-time or time.</summary>
public sealed record InstanceSearchFilter(string AttributeKey, ILWorkFlow.Contracts.Tasks.Requests.SearchOperator? Operator, JsonElement Value);

/// <summary>Body of POST .../workflow-instances/search. Every filter must match.</summary>
public sealed record InstanceSearchRequest(
    IReadOnlyList<InstanceSearchFilter>? Filters = null, string? WorkflowDefinitionId = null, string? Status = null, int Skip = 0, int Take = 50);

public sealed record InstanceSummary(string InstanceNumber, string WorkflowDefinitionId, string Status, string? CurrentStageKey,
    string CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>One page of instances, newest first, with the total for the whole search.</summary>
public sealed record InstanceSearchPage(IReadOnlyList<InstanceSummary> Items, long TotalCount);

/// <summary>Body of POST /api/v1/workflow-instances/history.</summary>
public sealed record InstanceHistoryRequest(string? InstanceNumber);

/// <summary>One entry of an instance's history (its audit), oldest first. action: a pressed action key, or a system entry
/// starting with '#' (#SUBMIT, #CANCEL). submitted_by_name: the user's display name (deleted users keep theirs; the user id when
/// the user has no employee details). field_diffs: what changed, when the backend has filled it in.</summary>
public sealed record InstanceHistoryEntry(string? StageKey, string Action, string? Remark, string SubmittedBy, string SubmittedByName, string? SubmittedByGroup,
    IReadOnlyList<string>? NextStageKeys, System.Text.Json.JsonElement? FieldDiffs, DateTimeOffset CreatedAt);

/// <summary>Body of POST /api/v1/instance-management/cancel: ends the whole instance (its Elsa run and every open task).</summary>
public sealed record CancelInstanceRequest(string? InstanceNumber, string? Remark, int? RowVersion);
