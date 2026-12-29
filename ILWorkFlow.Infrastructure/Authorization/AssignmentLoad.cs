using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Persistence.UserTasks;
using ILWorkFlow.Infrastructure.Workflows;

namespace ILWorkFlow.Infrastructure.Authorization;

/// <summary>The counts behind RoundRobin and BestAvailable, one query each: the database counts, no task is loaded.</summary>
public sealed class AssignmentLoad(ElsaTaskQuery tasks) : IAssignmentLoad
{
    /// <summary>BestAvailable: tasks assigned to each user that are not finished, across all workflows.</summary>
    public Task<IReadOnlyDictionary<string, int>> CountOpenTasksAsync(IReadOnlyCollection<string> userIds, CancellationToken ct) =>
        tasks.CountByAssigneeAsync(new UserTaskQuery { TenantId = "", Statuses = [UserTaskStatus.Assigned, UserTaskStatus.Completing] }, userIds, ct);

    /// <summary>
    /// RoundRobin: every review task Elsa created for this stage, in every version of the workflow (the definition ID
    /// is the family ID). Review tasks carry the stage-specific task type <see cref="TicketReview.StageTaskType"/>;
    /// correction tasks use another type, so they never take a turn.
    /// </summary>
    public Task<int> CountStageTasksAsync(string workflowDefinitionId, string stageKey, CancellationToken ct) =>
        tasks.CountAsync(new UserTaskQuery { TenantId = "", WorkflowDefinitionId = workflowDefinitionId, TaskType = TicketReview.StageTaskType(stageKey) }, ct);
}
