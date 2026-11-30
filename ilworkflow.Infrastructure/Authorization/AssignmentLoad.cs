using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using IlWorkflow.Infrastructure.Workflows;

namespace IlWorkflow.Infrastructure.Authorization;

/// <summary>Counts a user's tasks with Elsa's own task query ("assigned" scope = tasks whose assignee is that user).</summary>
public sealed class AssignmentLoad(IUserTaskRepository tasks) : IAssignmentLoad
{
    public async Task<int> CountAsync(string userId, bool openOnly, CancellationToken ct)
    {
        var subject = new ParticipantReference("", "default", UserTaskParticipantType.User, userId);
        var result = await tasks.QueryAsync(new UserTaskQuery
        {
            TenantId = "", Limit = 1, IncludeTotalCount = true,
            Scope = new UserTaskQueryScope("", subject, [], IsManager: false, UserTaskQueryScopeKind.Assigned, ExcludeBlocking: false),
            Statuses = openOnly ? [UserTaskStatus.Assigned, UserTaskStatus.Completing] : []
        }, ct);
        return result.TotalCount ?? 0;
    }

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
