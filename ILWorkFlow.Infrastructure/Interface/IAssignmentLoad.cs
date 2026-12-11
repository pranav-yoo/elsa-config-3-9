namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>How many tasks a user has. Infrastructure counts them with Elsa's own task query.</summary>
public interface IAssignmentLoad
{
    /// <summary>Tasks the user is working on now (assigned and not finished), across all workflows.</summary>
    Task<int> CountOpenTasksAsync(string userId, CancellationToken ct);

    /// <summary>How many review tasks Elsa has created so far for this stage of this workflow (all versions).</summary>
    Task<int> CountStageTasksAsync(string workflowDefinitionId, string stageKey, CancellationToken ct);
}
