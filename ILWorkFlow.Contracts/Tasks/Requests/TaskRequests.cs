using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace ILWorkFlow.Contracts.Tasks.Requests;

/// <summary>Body of claim and release. Send the task's current revision and a fresh operation ID (reuse it to retry the same command).</summary>
public sealed record TaskCommandRequest([Required] int? ExpectedRevision, [Required] string OperationId);

/// <summary>Reassign a task to another user (owner or supervisor).</summary>
public sealed record AssignTaskRequest(
    [Required] string UserId, string? Reason, [Required] int? ExpectedRevision, [Required] string OperationId);

/// <summary>Press a task button. <c>ActionKey</c> is a key configured on the stage (or RESUBMIT); <c>Data</c> carries the reason or comment.</summary>
public sealed record CompleteTaskRequest(
    [Required] string ActionKey, JsonElement? Data, [Required] int? ExpectedRevision, [Required] string OperationId);

/// <summary>Body of POST /api/v1/instance-management/tasks. scope: assigned | available | history | all (all: every task
/// for a configurator, the monitored workflows' tasks for a supervisor). status: an Elsa task status. Filters combine with
/// AND; workflow_instance_id is the Elsa instance id; filters (attribute conditions) use the instance-search shape. created_from/to bound the task's created_at.</summary>
public sealed record TaskListRequest(
    string? Scope = "assigned",
    string? Status = null,
    string? Cursor = null,
    int Limit = 50,
    bool IncludeTotalCount = false,
    string? WorkflowDefinitionId = null,
    string? InstanceNumber = null,
    string? StageKey = null,
    string? WorkflowInstanceId = null,
    DateTimeOffset? CreatedFrom = null,
    DateTimeOffset? CreatedTo = null,
    IReadOnlyList<ILWorkFlow.Contracts.WorkflowInstances.InstanceSearchFilter>? Filters = null);

/// <summary>One dashboard attribute of a task's workflow instance: its place, name and submitted value (null when empty).</summary>
public sealed record TaskAttribute(int Sequence, string? AttributeKey, string? DisplayName, string? Value);

/// <summary>GET /api/v1/instance-management/dashboard-count: task counts per workflow.</summary>
public sealed record DashboardCount(IReadOnlyList<WorkflowTaskCount> Workflows);

/// <summary>One workflow's tasks: pending (open, nobody holds it), assigned (held), completed. workflow_name is the
/// definition id; the office maps it from its workflow master.</summary>
public sealed record WorkflowTaskCount(string WorkflowDefinitionId, string WorkflowName, int PendingCount, int AssignedCount, int CompletedCount);
