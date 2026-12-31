namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>How many tasks a user has. Infrastructure counts them with Elsa's own task query.</summary>
public interface IAssignmentLoad
{
    /// <summary>Tasks each user is working on now (assigned and not finished), across all workflows; a user with none is left out.</summary>
    Task<IReadOnlyDictionary<string, int>> CountOpenTasksAsync(IReadOnlyCollection<string> userIds, CancellationToken ct);

    /// <summary>How many review tasks Elsa has created so far for this stage of this workflow (all versions).</summary>
    Task<int> CountStageTasksAsync(string workflowDefinitionId, string stageKey, CancellationToken ct);
}
