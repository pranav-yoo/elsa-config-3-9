namespace ILWorkFlow.Application.Interface;

public interface IWorkflowConfigurationService
{
    /// <summary>A null version returns the latest version of the definition.</summary>
    Task<WorkflowConfiguration> GetAsync(string workflowDefinitionId, int? workflowVersion, CancellationToken ct);
    /// <summary>The definition's versions, oldest first, with their status; only <paramref name="workflowVersion"/> when given.</summary>
    Task<WorkflowVersionResponse[]> GetVersionsAsync(string workflowDefinitionId, int? workflowVersion, CancellationToken ct);
    Task<WorkflowConfiguration> SaveAsync(SaveConfigurationRequest request, CancellationToken ct);
    Task ValidateAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct);
    Task<WorkflowConfiguration> PublishAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct);
    /// <summary>Takes the published version down and makes it an editable draft again; 409 while any instance uses it.</summary>
    Task<WorkflowConfiguration> UnpublishAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct);
    /// <summary>Unpublishes the version when it is published, publishes it otherwise.</summary>
    Task<WorkflowConfiguration> UpdateStateAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct);

    /// <summary>
    /// The version tickets start on: Elsa's published version of the definition, with the setup it was built from.
    /// 404 when nothing is published, 403 when that version was not made through this API, 409 when it is not fully
    /// published (Ready and Frozen) or its Elsa JSON was changed outside this API.
    /// </summary>
    Task<PublishedSetup> GetPublishedAsync(string workflowDefinitionId, CancellationToken ct);
}
