using FluentValidation;

namespace ILWorkFlow.Application.Services;

/// <summary>
/// Saves, validates and publishes workflow configurations: request and setup validation, the attribute configuration check
/// and version status live here; <see cref="IWorkflowConfigurationVersionInfra"/> stores rows and drives Elsa.
///
/// Save request rules:
/// <list type="bullet">
/// <item>No workflow_definition_id: create a new definition (Elsa generates the ID) at version 1.</item>
/// <item>workflow_definition_id only: create that definition, or its next version once the latest is published (409 while a draft exists).</item>
/// <item>workflow_definition_id + workflow_version: update that draft (published versions are read-only).</item>
/// </list>
/// </summary>
public sealed class WorkflowConfigurationService(
    IWorkflowConfigurationVersionInfra versions,
    WorkflowConfigurationValidator validator,
    IAttributeConfigurationLookup attributeConfigurations) : IWorkflowConfigurationService
{
    public async Task<WorkflowConfiguration> GetAsync(string workflowDefinitionId, int? workflowVersion, CancellationToken ct) =>
        await versions.FindAsync(workflowDefinitionId, workflowVersion, ct)
        ?? throw new DomainException(ErrorCode.NotFound, "Configuration version not found.");

    public async Task<WorkflowVersionResponse[]> GetVersionsAsync(string workflowDefinitionId, int? workflowVersion, CancellationToken ct)
    {
        // All versions are read even for one: its status depends on which version was published last.
        var rows = await versions.ListAsync(workflowDefinitionId, ct);
        var latestPublished = rows.Where(x => x.Frozen && x.Ready).Select(x => (int?)x.DefinitionVersion).Max();
        return [.. rows.Where(x => workflowVersion == null || x.DefinitionVersion == workflowVersion)
            .Select(x => new WorkflowVersionResponse(x.DefinitionVersion, VersionStatus(x.Frozen, x.DefinitionVersion, latestPublished),
                x.Revision, x.AttrConfigVersionId))];
    }

    /// <summary>Draft until published; then Published while it is the newest published version, Retired once a newer one is.</summary>
    public static string VersionStatus(bool frozen, int version, int? latestPublishedVersion) =>
        !frozen ? "Draft" : version == latestPublishedVersion ? "Published" : "Retired";

    public async Task<WorkflowConfiguration> SaveAsync(SaveConfigurationRequest request, CancellationToken ct)
    {
        await new SaveConfigurationRequestValidator().ValidateAndThrowAsync(request, ct);
        var definitionId = string.IsNullOrWhiteSpace(request.WorkflowDefinitionId) ? null : request.WorkflowDefinitionId;
        var setup = request.Configuration.ToSetup();
        // Validate before touching Elsa, so a bad request never leaves an orphan draft behind.
        await validator.ValidateAndThrowAsync(setup, ct);
        await CheckAttributeConfigurationAsync(definitionId, request.AttrConfigVersionId, setup, ct);
        return await versions.SaveDraftAsync(definitionId, request.WorkflowVersion, setup, request.AttrConfigVersionId, ct);
    }

    public async Task ValidateAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct)
    {
        var row = await GetAsync(workflowDefinitionId, workflowVersion, ct);
        await validator.ValidateAndThrowAsync(ConfigurationJson.Read<WorkflowSetup>(row.ConfigurationJson), ct);
    }

    /// <summary>Publishes through Elsa. Users or roles may have changed since the draft was saved, so the setup is validated again.</summary>
    public Task<WorkflowConfiguration> PublishAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct) =>
        versions.PublishAsync(workflowDefinitionId, workflowVersion, (setup, token) => validator.ValidateAndThrowAsync(setup, token), ct);

    /// <summary>Takes the published version down and makes it an editable draft again; 409 while anything runs on it.</summary>
    public Task<WorkflowConfiguration> UnpublishAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct) =>
        versions.UnpublishAsync(workflowDefinitionId, workflowVersion, ct);

    public Task<PublishedSetup> GetPublishedAsync(string workflowDefinitionId, CancellationToken ct) =>
        versions.GetPublishedAsync(workflowDefinitionId, ct);

    /// <summary>
    /// The attributes a workflow declares are the ones its Elsa instances route on, so each must be marked
    /// applicable_in_workflow in the paired attribute configuration version (attr_config_version_id). Nothing is saved otherwise.
    /// </summary>
    private async Task CheckAttributeConfigurationAsync(string? definitionId, int? attrConfigVersionId, WorkflowSetup setup, CancellationToken ct)
    {
        if (attrConfigVersionId is not { } version) return;
        var payload = (definitionId is null ? null : await attributeConfigurations.FindPayloadAsync(definitionId, version, ct))
            ?? throw new ValidationException([new("attr_config_version_id", $"Attribute configuration version {version} does not exist for this workflow definition.")]);
        var missing = InstanceData.NotApplicableInWorkflow(setup.Attributes, InstanceData.Attributes(payload));
        if (missing.Count > 0)
            throw new ValidationException(missing.Select(key => new FluentValidation.Results.ValidationFailure("attributes",
                $"Attribute '{key}' is not applicable_in_workflow in attribute configuration version {version}.")));
    }
}
