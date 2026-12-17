using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using ILWorkFlow.Contracts.SharedContracts;

namespace ILWorkFlow.Contracts.Tasks.Requests;

/// <summary>Body of tasks/claim and tasks/release. Send the task's current revision and a fresh operation ID (reuse it to retry the same command).</summary>
public sealed record TaskCommandRequest([Required] string TaskId, [Required] int? ExpectedRevision, [Required] string OperationId);

/// <summary>Body of tasks/assign: reassign a task to another user (owner or supervisor).</summary>
public sealed record AssignTaskRequest(
    [Required] string TaskId, [Required] string UserId, string? Reason, [Required] int? ExpectedRevision, [Required] string OperationId);

/// <summary>Body of POST /api/v1/instance-management/tasks. scope: Available | Pending (default) | All, the same
/// tasks the dashboard count of that name counts (All: every task for a configurator, the monitored workflows' tasks for a
/// supervisor). status: an Elsa task status, replacing the scope's own (Pending: Assigned; Available: Unassigned, Available). Filters combine with AND; filters (attribute conditions) use the instance-search shape.
/// created_from/to bound the task's created_at. sort_by and sort_order order the list (default Created, Desc: newest first);
/// sort_attribute_key sorts by a searchable attribute's value instead (one of task-filters' attributes; tasks without a value
/// come last, ties newest first).</summary>
public sealed record TaskListRequest(
    TaskListScope? Scope = TaskListScope.Pending,
    TaskListStatus? Status = null,
    int PageNo = 1,
    int PageSize = Paging.DefaultSize,
    string? WorkflowDefinitionId = null,
    string? InstanceNumber = null,
    DateTimeOffset? CreatedFrom = null,
    DateTimeOffset? CreatedTo = null,
    IReadOnlyList<ILWorkFlow.Contracts.WorkflowInstances.InstanceSearchFilter>? Filters = null,
    TaskSortBy? SortBy = TaskSortBy.Created,
    SortOrder? SortOrder = Requests.SortOrder.Desc,
    string? SortAttributeKey = null);

/// <summary>One dashboard attribute of a task's workflow instance: its place, name and submitted value (null when empty).</summary>
public sealed record TaskAttribute(int Sequence, string? AttributeKey, string? DisplayName, string? Value);

/// <summary>POST /api/v1/instance-management/task-filters: what POST .../tasks can filter and sort on for one workflow.
/// scopes, statuses and sort_by are the values scope, status and sort_by accept; attributes feed filters (the searchable
/// attributes of the published version's attribute configuration). instance_number, created_from and created_to are free
/// input and always available.</summary>
public sealed record TaskFilterOptions(IReadOnlyList<TaskListScope> Scopes, IReadOnlyList<TaskListStatus> Statuses,
    IReadOnlyList<TaskSortBy> SortBy, IReadOnlyList<TaskFilterAttribute> Attributes);

public sealed record TaskFilterAttribute(string AttributeKey, string? DisplayName, string? DataType);

/// <summary>POST /api/v1/instance-management/dashboard-count: one row per workflow I can raise or take part in, plus (for a
/// configurator or supervisor) every workflow of the all view.</summary>
public sealed record DashboardCount(IReadOnlyList<WorkflowTaskCount> Workflows);

/// <summary>One workflow's numbers. Tasks: available (I could claim; null when my role cannot claim) and pending (I hold, still
/// open; correction tasks too). Instances I take part in (raised, or a task I completed): running (open, and I hold no open
/// task on it) and completed (the whole instance finished). all_*: everyone's tasks (available: nobody holds them; pending:
/// held) and instances (running, completed); null unless I am a configurator (every workflow) or a supervisor (the
/// workflows I monitor). Drafts and cancelled instances count nowhere. workflow_name is the definition id; the office maps
/// it from its workflow master.</summary>
public sealed record WorkflowTaskCount(string WorkflowDefinitionId, string WorkflowName,
    int? MyAvailableCount, int MyPendingCount, int MyRunningCount, int MyCompletedCount,
    int? AllAvailableCount, int? AllPendingCount, int? AllRunningCount, int? AllCompletedCount);

/// <summary>Body of POST /api/v1/instance-management/task-filters.</summary>
public sealed record TaskFiltersRequest(string? WorkflowDefinitionId);

/// <summary>Body of POST /api/v1/instance-management/dashboard-count. Empty: every workflow. Which blocks come back is decided
/// from the token: mine always; all only for a configurator or a supervisor.</summary>
public sealed record DashboardCountRequest(string? WorkflowDefinitionId = null);

/// <summary>Body of POST /api/v1/instance-management/tasks/get.</summary>
public sealed record GetTaskRequest(string? TaskId);

/// <summary>Body of POST /api/v1/instance-management/tasks/events: the task's events, a page at a time.</summary>
public sealed record TaskEventsRequest(string? TaskId, int PageNo = 1, int PageSize = Paging.DefaultSize);
