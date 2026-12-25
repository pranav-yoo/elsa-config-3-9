using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using ILWorkFlow.Infrastructure.Workflows;

namespace ILWorkFlow.Infrastructure.Authorization;

/// <summary>
/// The counts behind RoundRobin and BestAvailable, read with Elsa's own task query. Only the total is used
/// (<c>Limit = 1</c>, <c>IncludeTotalCount</c>), so no task rows are loaded.
/// </summary>
public sealed class AssignmentLoad(IUserTaskRepository tasks) : IAssignmentLoad
{
    /// <summary>BestAvailable: tasks assigned to the user that are not finished ("assigned" scope), across all workflows.</summary>
    public async Task<int> CountOpenTasksAsync(string userId, CancellationToken ct)
    {
        var subject = new ParticipantReference("", "default", UserTaskParticipantType.User, userId);
        var result = await tasks.QueryAsync(new UserTaskQuery
        {
            TenantId = "", Limit = 1, IncludeTotalCount = true,
            Scope = new UserTaskQueryScope("", subject, [], IsManager: false, UserTaskQueryScopeKind.Assigned, ExcludeBlocking: false),
            Statuses = [UserTaskStatus.Assigned, UserTaskStatus.Completing]
        }, ct);
        return result.TotalCount ?? 0;
    }

    /// <summary>
    /// RoundRobin: every review task Elsa created for this stage, in every version of the workflow (the definition ID
    /// is the family ID). Review tasks carry the stage-specific task type <see cref="TicketReview.StageTaskType"/>;
    /// correction tasks use another type, so they never take a turn.
    /// </summary>
    public async Task<int> CountStageTasksAsync(string workflowDefinitionId, string stageKey, CancellationToken ct)
    {
        var result = await tasks.QueryAsync(new UserTaskQuery
        {
            TenantId = "", Limit = 1, IncludeTotalCount = true,
            WorkflowDefinitionId = workflowDefinitionId, TaskType = TicketReview.StageTaskType(stageKey)
        }, ct);
        return result.TotalCount ?? 0;
    }
}
