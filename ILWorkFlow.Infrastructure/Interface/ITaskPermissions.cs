namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>What a user may do with tasks, from the permissions of their Elsa role (Infrastructure reads Elsa Identity).</summary>
public interface ITaskPermissions
{
    /// <summary>True when the user's role grants user-tasks:claim and user-tasks:complete: a reviewer (Agent, Configurator).
    /// A Requester completes only their own corrections, so complete alone is not enough.</summary>
    Task<bool> CanReviewTasksAsync(string userId, CancellationToken ct);

    /// <summary>Those of these users who can review tasks, in the given order: two queries, however many users.</summary>
    Task<IReadOnlyList<string>> ReviewersAsync(IReadOnlyCollection<string> userIds, CancellationToken ct);
}
