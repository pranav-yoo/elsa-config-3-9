using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using ILWorkFlow.Contracts.SharedContracts;

namespace ILWorkFlow.Contracts.Tasks.Requests;

/// <summary>Body of tasks/claim and tasks/release. Send the task's current revision and a fresh operation ID (reuse it to retry the same command).</summary>
public sealed record TaskCommandRequest([Required] string TaskId, [Required] int? ExpectedRevision, [Required] string OperationId);

/// <summary>Body of tasks/assign: reassign a task to another user (owner or supervisor).</summary>
public sealed record AssignTaskRequest(
    [Required] string TaskId, [Required] string UserId, string? Reason, [Required] int? ExpectedRevision, [Required] string OperationId);

/// <summary>Body of POST /api/v1/instance-management/tasks. scope: Available | Pending (default) | Running | Completed | All, one row per instance, the same work the
/// dashboard count of that name counts (All: every submitted instance for a configurator, the monitored workflows' for a monitor whose role may view tasks; read-only
/// unless the role may assign or cancel).
/// mine: only my own Available, Pending, Running or Completed, for someone whose dashboard counts everyone's (a configurator or monitor);
/// no effect on All or for anyone else.
/// status: the status the row shows. Completed and Cancelled mean the whole instance; any other, an instance with a task in it. Filters
/// combine with AND; filters (attribute conditions) use the instance-search shape. created_from/to (dates, inclusive, UTC)
/// bound the day the task's instance was raised. sort_by: created_at or updated_at (the instance's) or a searchable attribute_key
/// (task-filters lists them), sort_order Asc (default) or Desc; instances without a value come last, ties newest first. Without
/// sort_by: newest instance first.</summary>
public sealed record TaskListRequest(
    TaskListScope? Scope = TaskListScope.Pending,
    TaskListStatus? Status = null,
    int PageNo = 1,
    int PageSize = Paging.DefaultSize,
    string? WorkflowDefinitionId = null,
    string? InstanceNumber = null,
    DateOnly? CreatedFrom = null,
    DateOnly? CreatedTo = null,
    IReadOnlyList<ILWorkFlow.Contracts.WorkflowInstances.InstanceSearchFilter>? Filters = null,
    string? SortBy = null,
    SortOrder? SortOrder = null,
    bool Mine = false);

/// <summary>One dashboard attribute of a task's workflow instance: its place, name and submitted value (null when empty).</summary>
public sealed record TaskAttribute(int Sequence, string? AttributeKey, string? DisplayName, string? Value);

/// <summary>POST /api/v1/instance-management/task-filters: what POST .../tasks can filter and sort on for one workflow.
/// scopes, statuses, sort_by and sort_orders are the values scope, status, sort_by and sort_order accept (sort_by: the instance's
/// dates, then the searchable attributes); attributes feed filters (the searchable attributes of the published version's
/// attribute configuration). instance_number, created_from and created_to are free
/// input and always available.</summary>
public sealed record TaskFilterOptions(IReadOnlyList<TaskListScope> Scopes, IReadOnlyList<TaskListStatus> Statuses,
    IReadOnlyList<string> SortBy, IReadOnlyList<SortOrder> SortOrders, IReadOnlyList<TaskFilterAttribute> Attributes);

/// <param name="DomainValues">A Dropdown attribute's choices (a filter sends the code); empty until the office fills them from
/// the attribute's master_code. Null for any other data type.</param>
public sealed record TaskFilterAttribute(string AttributeKey, string? DisplayName, string? DataType, IReadOnlyList<DomainValue>? DomainValues);

/// <summary>One choice of a Dropdown attribute: the name to show and the code stored and filtered on.</summary>
public sealed record DomainValue(string Name, string Code);

/// <summary>POST /api/v1/instance-management/dashboard-count: one row per workflow. The token picks the view: a configurator
/// (every workflow) or a monitor whose role may view tasks (the workflows they monitor) sees everyone's numbers, and a monitor their own in the other workflows; anyone else their own, for every
/// workflow they can raise or take part in.</summary>
public sealed record DashboardCount(IReadOnlyList<WorkflowTaskCount> Workflows);

/// <summary>One workflow's numbers. Everyone's view: all count instances: available = with a task nobody holds, pending = with a held task, running and completed =
/// instances. Own view: available = with a task I could claim (null when my role cannot claim), pending = with a task I hold (correction
/// tasks too), running = instances I raised or completed a task on that are open and where I hold no task, completed = those
/// instances finished as a whole. Drafts and cancelled instances count nowhere. workflow_name is the definition id; the office
/// maps it from its workflow master.</summary>
public sealed record WorkflowTaskCount(string WorkflowDefinitionId, string WorkflowName, int? AvailableCount, int PendingCount, int RunningCount,
    int CompletedCount);

/// <summary>Body of POST /api/v1/instance-management/task-filters.</summary>
public sealed record TaskFiltersRequest(string? WorkflowDefinitionId);

/// <summary>Body of POST /api/v1/instance-management/dashboard-count. Empty: every workflow. Whose numbers come back is decided
/// from the token (see <see cref="DashboardCount"/>).</summary>
public sealed record DashboardCountRequest(string? WorkflowDefinitionId = null);

/// <summary>Body of POST /api/v1/instance-management/tasks/get.</summary>
public sealed record GetTaskRequest(string? TaskId);

