namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>
/// Configuration version rows and their Elsa definition versions. Each write runs in one transaction under a per-definition
/// advisory lock, so the state checks it makes (draft or published, in use or not) cannot race.
/// </summary>
public interface IWorkflowConfigurationVersionInfra
{
    /// <summary>One version, or the latest when <paramref name="workflowVersion"/> is null; null when none.</summary>
    Task<WorkflowConfiguration?> FindAsync(string workflowDefinitionId, int? workflowVersion, CancellationToken ct);

    /// <summary>Every version of the definition, oldest first (read-only).</summary>
    Task<List<WorkflowConfiguration>> ListAsync(string workflowDefinitionId, CancellationToken ct);

    /// <summary>
    /// Stores <paramref name="setup"/> as an Elsa draft and its row. No definition id: a new definition. Id only: that
    /// definition, or its next version once the latest is published (400 while a draft exists). Id and version: that draft
    /// (400 once published).
    /// </summary>
    Task<WorkflowConfiguration> SaveDraftAsync(string? workflowDefinitionId, int? workflowVersion, WorkflowSetup setup,
        int? attrConfigVersionId, CancellationToken ct);

    /// <summary>Publishes a draft through Elsa (400 for a retired version) after <paramref name="validate"/> accepts the stored setup (run inside the lock).</summary>
    Task<WorkflowConfiguration> PublishAsync(string workflowDefinitionId, int workflowVersion,
        Func<WorkflowSetup, CancellationToken, Task> validate, CancellationToken ct);

    /// <summary>Retires the published version for good; 400 while an Elsa or workflow instance uses it.</summary>
    Task<WorkflowConfiguration> UnpublishAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct);

    /// <summary>The published version tickets start on; 404, 403 or 400 when there is none made through this API.</summary>
    Task<PublishedSetup> GetPublishedAsync(string workflowDefinitionId, CancellationToken ct);
}

/// <param name="DefinitionVersionId">Elsa's id of the exact published version: start tickets on this, never on "the latest".</param>
public sealed record PublishedSetup(string DefinitionVersionId, WorkflowSetup Setup);
