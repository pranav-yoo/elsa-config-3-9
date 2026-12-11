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

    /// <summary>
    /// The version tickets start on: Elsa's published version of the definition, with the setup it was built from.
    /// 404 when nothing is published, 403 when that version was not made through this API, 409 when it is not fully
    /// published (Ready and Frozen) or its Elsa JSON was changed outside this API.
    /// </summary>
    Task<PublishedSetup> GetPublishedAsync(string workflowDefinitionId, CancellationToken ct);
}

/// <param name="DefinitionVersionId">Elsa's id of the exact published version: start tickets on this, never on "the latest".</param>
public sealed record PublishedSetup(string DefinitionVersionId, WorkflowSetup Setup);


// shortcut: the database row lives here only while IWorkflowConfigurationService returns it; it moves to
// Infrastructure/Persistence/Entities once the service returns contracts (Workflow configuration: Application service + Infra).
/// <summary>
/// Database row (ilworkflow.workflow_configurations) for ONE version of an Elsa workflow definition.
/// Elsa stores the generated flowchart; this row stores the readable setup it was generated from.
/// </summary>
public sealed class WorkflowConfiguration
{
    public long Id { get; set; }
    public string TenantId { get; set; } = "";
    /// <summary>Elsa definition ID, shared by all versions.</summary>
    public string DefinitionId { get; set; } = "";
    /// <summary>Elsa's ID of this exact version.</summary>
    public string DefinitionVersionId { get; set; } = "";
    public int DefinitionVersion { get; set; }
    /// <summary>The attribute configuration version (of the same definition) this version uses; null when not paired.</summary>
    public int? AttrConfigVersionId { get; set; }
    /// <summary>Grows on every save/publish. Used by EF Core as a concurrency token.</summary>
    public long Revision { get; set; } = 1;
    /// <summary>Set on publish: a published setup cannot be edited. Cleared only by unpublishing, which requires that no
    /// instance runs on the version.</summary>
    public bool Frozen { get; set; }
    /// <summary>True once Elsa has successfully published this version, so tickets may start.</summary>
    public bool Ready { get; set; }
    /// <summary>SHA-256 of the generated Elsa JSON, to detect edits made outside this API.</summary>
    public string DefinitionHash { get; set; } = "";
    /// <summary>The <see cref="Configuration.WorkflowSetup"/> as JSON.</summary>
    public string ConfigurationJson { get; set; } = "{}";
}
