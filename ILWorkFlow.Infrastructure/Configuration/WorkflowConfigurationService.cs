using System.Security.Cryptography;
using System.Text;
using Elsa.Common.Models;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Entities;
using Elsa.Workflows.Management.Filters;
using Elsa.Workflows.Models;
using FluentValidation;
using ILWorkFlow.Core.WorkflowInstances;
using ILWorkFlow.Infrastructure.AttributeConfigurations;
using ILWorkFlow.Infrastructure.Persistence;
using ILWorkFlow.Infrastructure.Workflows;
using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.Configuration;

/// <summary>
/// Saves, validates and publishes workflow configurations. Elsa owns drafts, versions and publishing;
/// this service keeps one <see cref="WorkflowConfiguration"/> row next to each Elsa version.
///
/// Save request rules:
/// <list type="bullet">
/// <item>No workflow_definition_id: create a new definition (Elsa generates the ID) at version 1.</item>
/// <item>workflow_definition_id only: create that definition, or its next version once the latest is published (409 while a draft exists).</item>
/// <item>workflow_definition_id + workflow_version: update that draft (published versions are read-only).</item>
/// </list>
/// </summary>
public sealed class WorkflowConfigurationService(
    ApplicationDbContext db,
    IWorkflowDefinitionPublisher publisher,
    IWorkflowDefinitionStore definitions,
    WorkflowDefinitionBuilder builder,
    WorkflowConfigurationValidator validator,
    AttributeConfigurationService attributeConfigurations,
    IWorkflowInstanceStore elsaInstances) : IWorkflowConfigurationService
{
    public async Task<WorkflowConfiguration> GetAsync(string workflowDefinitionId, int? workflowVersion, CancellationToken ct)
    {
        var versions = db.WorkflowConfigurations.Where(x => x.TenantId == "" && x.DefinitionId == workflowDefinitionId);
        var row = workflowVersion is { } version
            ? await versions.SingleOrDefaultAsync(x => x.DefinitionVersion == version, ct)
            : await versions.OrderByDescending(x => x.DefinitionVersion).FirstOrDefaultAsync(ct);
        return row ?? throw new DomainException(ErrorCode.NotFound, "Configuration version not found.");
    }

    public async Task<WorkflowVersionResponse[]> GetVersionsAsync(string workflowDefinitionId, int? workflowVersion, CancellationToken ct)
    {
        // All versions are read even for one: its status depends on which version was published last.
        var rows = await db.WorkflowConfigurations.AsNoTracking()
            .Where(x => x.TenantId == "" && x.DefinitionId == workflowDefinitionId)
            .OrderBy(x => x.DefinitionVersion)
            .ToListAsync(ct);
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

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (row, definition) = request.WorkflowVersion is { } version
            ? await OpenDraftAsync(definitionId!, version, ct)
            : await CreateDefinitionAsync(definitionId, ct);

        definition.Name = definition.DefinitionId;
        definition.MaterializerName = "Json";
        definition.StringData = builder.Build(setup);
        definition.Inputs = TicketState.Inputs();
        definition.Outputs = TicketState.Outputs();
        await publisher.SaveDraftAsync(definition, ct);

        // Elsa assigns these when the draft is stored, so copy them afterwards.
        row.DefinitionId = definition.DefinitionId;
        row.DefinitionVersionId = definition.Id;
        row.DefinitionVersion = definition.Version;
        row.ConfigurationJson = ConfigurationJson.Write(setup);
        row.AttrConfigVersionId = request.AttrConfigVersionId;
        row.DefinitionHash = await StoredHashAsync(definition.Id, ct);
        row.Ready = false;

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return row;
    }

    public async Task ValidateAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct)
    {
        var row = await GetAsync(workflowDefinitionId, workflowVersion, ct);
        await validator.ValidateAndThrowAsync(ConfigurationJson.Read<WorkflowSetup>(row.ConfigurationJson), ct);
    }

    /// <summary>Publishes through Elsa. The row becomes Ready (tickets may start) only after Elsa succeeds.</summary>
    public async Task<WorkflowConfiguration> PublishAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var row = await GetAsync(workflowDefinitionId, workflowVersion, ct);
        await LockDefinitionAsync(row.DefinitionId, ct);
        await db.Entry(row).ReloadAsync(ct);
        if (row.Ready) return row; // already published: publishing twice is harmless

        // Users or roles may have changed since the draft was saved.
        await validator.ValidateAndThrowAsync(ConfigurationJson.Read<WorkflowSetup>(row.ConfigurationJson), ct);

        var definition = await FindVersionAsync(row.DefinitionVersionId, ct);
        if (Hash(definition.StringData) != row.DefinitionHash)
            throw new DomainException(ErrorCode.Conflict, "The Elsa draft was changed outside this API. Save the configuration again.");

        var result = await publisher.PublishAsync(definition, ct);
        if (!result.Succeeded)
            throw Errors.Validation("Elsa rejected the definition: " + string.Join("; ", result.ValidationErrors.Select(error => error.Message)));

        row.DefinitionHash = await StoredHashAsync(definition.Id, ct);
        row.Frozen = true; // reset only by UnpublishAsync, once no instance uses this version
        row.Ready = true;
        row.Revision++;
        // Elsa keeps one published version per definition: the one it replaced can take no new tickets.
        await db.WorkflowConfigurations.Where(x => x.TenantId == row.TenantId && x.DefinitionId == row.DefinitionId && x.Id != row.Id && x.Ready)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Ready, false), ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return row;
    }

    /// <summary>
    /// Takes the published version down (Elsa retracts it) and makes it an editable draft again. Refused (409) while an
    /// Elsa instance runs on it or a workflow instance (draft or open) is pinned to it.
    /// </summary>
    public async Task<WorkflowConfiguration> UnpublishAsync(string workflowDefinitionId, int workflowVersion, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var row = await GetAsync(workflowDefinitionId, workflowVersion, ct);
        await LockDefinitionAsync(row.DefinitionId, ct);
        await db.Entry(row).ReloadAsync(ct);
        var definition = await FindVersionAsync(row.DefinitionVersionId, ct);
        if (!row.Ready || !definition.IsPublished) throw new DomainException(ErrorCode.Conflict, "Only the published version can be unpublished.");
        if (await db.WorkflowConfigurations.AnyAsync(x => x.TenantId == row.TenantId && x.DefinitionId == row.DefinitionId
                && x.DefinitionVersion > row.DefinitionVersion, ct))
            throw new DomainException(ErrorCode.Conflict, "A newer version exists: publish or update that one instead of unpublishing this.");

        // shortcut: an instance started between this count and the retract is not seen; take the definition lock in
        // WorkflowInstanceService and TicketService too if unpublishing ever happens under load.
        var running = await elsaInstances.CountAsync(new WorkflowInstanceFilter
            { DefinitionVersionId = row.DefinitionVersionId, WorkflowStatus = Elsa.Workflows.WorkflowStatus.Running }, ct);
        var pinned = await db.WorkflowInstances.CountAsync(x => x.DefinitionVersionId == row.DefinitionVersionId
            && (x.Status == InstanceStatus.Draft || x.Status == InstanceStatus.Open), ct);
        if (running + pinned > 0)
            throw new DomainException(ErrorCode.Conflict, $"Version {row.DefinitionVersion} is in use: {running} running Elsa instance(s), {pinned} draft or open workflow instance(s). Unpublish it once they finish.");

        await publisher.RetractAsync(definition, ct);
        row.DefinitionHash = await StoredHashAsync(definition.Id, ct);
        row.Frozen = false;
        row.Ready = false;
        row.Revision++;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return row;
    }

    public async Task<PublishedSetup> GetPublishedAsync(string workflowDefinitionId, CancellationToken ct)
    {
        var definition = await definitions.FindAsync(new WorkflowDefinitionFilter { DefinitionId = workflowDefinitionId, VersionOptions = VersionOptions.Published }, ct)
            ?? throw new DomainException(ErrorCode.NotFound, "Published definition not found.");
        var row = await db.WorkflowConfigurations.AsNoTracking().SingleOrDefaultAsync(x => x.DefinitionVersionId == definition.Id, ct)
            ?? throw new DomainException(ErrorCode.Forbidden, "Only configured published workflows can be submitted.");
        if (!row.Ready || !row.Frozen || Hash(definition.StringData) != row.DefinitionHash)
            throw new DomainException(ErrorCode.Conflict, "This workflow version is not fully published or was changed outside the configuration API.");
        return new(definition.Id, ConfigurationJson.Read<WorkflowSetup>(row.ConfigurationJson));
    }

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

    /// <summary>SHA-256 of the generated Elsa JSON. Used to detect edits made outside this API.</summary>
    public static string Hash(string? elsaJson) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(elsaJson ?? "")));

    private async Task<(WorkflowConfiguration Row, WorkflowDefinition Definition)> OpenDraftAsync(string definitionId, int version, CancellationToken ct)
    {
        var row = await GetAsync(definitionId, version, ct);
        await LockDefinitionAsync(row.DefinitionId, ct);
        await db.Entry(row).ReloadAsync(ct); // re-read inside the lock

        if (row.Frozen)
            throw new DomainException(ErrorCode.Conflict, "Published versions cannot be edited.");
        var definition = await FindVersionAsync(row.DefinitionVersionId, ct);
        if (definition.IsPublished)
            throw new DomainException(ErrorCode.Conflict, "This Elsa version is already published.");

        row.Revision++;
        return (row, definition);
    }

    private async Task<(WorkflowConfiguration Row, WorkflowDefinition Definition)> CreateDefinitionAsync(string? definitionId, CancellationToken ct)
    {
        if (definitionId is not null)
        {
            await LockDefinitionAsync(definitionId, ct);
            if (await DefinitionExistsAsync(definitionId, ct)) return await NextVersionAsync(definitionId, ct);
        }

        var definition = await publisher.NewAsync(cancellationToken: ct);
        if (definitionId is not null) definition.DefinitionId = definitionId;
        return (AddRow(definition), definition);
    }

    /// <summary>The definition exists: open its next version, Elsa's copy of the latest. One draft at a time, so 409 while the
    /// latest version is still a draft.</summary>
    private async Task<(WorkflowConfiguration Row, WorkflowDefinition Definition)> NextVersionAsync(string definitionId, CancellationToken ct)
    {
        var latest = await db.WorkflowConfigurations.Where(x => x.TenantId == "" && x.DefinitionId == definitionId)
            .OrderByDescending(x => x.DefinitionVersion).FirstOrDefaultAsync(ct);
        if (latest is null)
        {
            // Elsa stores its draft outside our transaction, so a save that failed afterwards leaves an unpublished Elsa
            // draft with no row of ours: this save takes it over. A published version made elsewhere stays refused.
            var orphan = await definitions.FindAsync(new WorkflowDefinitionFilter { DefinitionId = definitionId, VersionOptions = VersionOptions.Latest }, ct);
            return orphan is { IsPublished: false }
                ? (AddRow(orphan), orphan)
                : throw new DomainException(ErrorCode.Conflict, "This definition was published outside the configuration API.");
        }
        if (!latest.Frozen)
            throw new DomainException(ErrorCode.Conflict, $"Version {latest.DefinitionVersion} is still a draft: send workflow_version {latest.DefinitionVersion} to update it.");

        var definition = await publisher.GetDraftAsync(definitionId, VersionOptions.Latest, ct);
        if (definition is null || definition.Version <= latest.DefinitionVersion)
            throw new DomainException(ErrorCode.Conflict, "Elsa could not open a new version of this definition.");
        return (AddRow(definition), definition);
    }

    private WorkflowConfiguration AddRow(WorkflowDefinition definition)
    {
        var row = new WorkflowConfiguration { DefinitionId = definition.DefinitionId, DefinitionVersionId = definition.Id, DefinitionVersion = definition.Version };
        db.WorkflowConfigurations.Add(row);
        return row;
    }

    private async Task<bool> DefinitionExistsAsync(string definitionId, CancellationToken ct) =>
        await definitions.FindAsync(new WorkflowDefinitionFilter { DefinitionId = definitionId, VersionOptions = VersionOptions.Latest }, ct) is not null;

    private async Task<WorkflowDefinition> FindVersionAsync(string versionId, CancellationToken ct) =>
        await definitions.FindAsync(new WorkflowDefinitionFilter { Id = versionId }, ct) ?? throw new DomainException(ErrorCode.Conflict, "The Elsa draft is missing.");

    private async Task<string> StoredHashAsync(string versionId, CancellationToken ct) => Hash((await FindVersionAsync(versionId, ct)).StringData);


    /// <summary>
    /// PostgreSQL advisory lock held until the transaction ends. Two saves of the same definition (even on
    /// different servers) run one after the other instead of racing.
    /// </summary>
    private Task<int> LockDefinitionAsync(string definitionId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({definitionId}, 0))", ct);
}
