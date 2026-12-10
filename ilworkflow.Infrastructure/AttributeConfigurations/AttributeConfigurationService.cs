using IlWorkflow.Contracts.AttributeConfigurations;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.AttributeConfigurations;

/// <summary>Saves and reads attribute configuration versions (POST /api/v1/attribute-configurations and .../get-version).</summary>
public sealed class AttributeConfigurationService(ApplicationDbContext db)
{
    /// <summary>How configuration_json is stored: the API's snake_case JSON.</summary>
    public static readonly System.Text.Json.JsonSerializerOptions Json =
        new(System.Text.Json.JsonSerializerDefaults.Web) { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower };

    /// <summary>
    /// Creates the version, or replaces the attributes of an existing one (409 once it is frozen). attribute_key must be
    /// unique across the whole configuration (400). The status stays as stored; a new version starts Active.
    /// </summary>
    public async Task<AttributeConfigurationVersionDto> SaveAsync(System.Security.Claims.ClaimsPrincipal caller, SaveAttributeConfigurationRequest request,
        CancellationToken ct)
    {
        var errors = AttributeConfigurationRules.Errors(request);
        if (errors.Count > 0)
            throw new FluentValidation.ValidationException(errors.Select(error => new FluentValidation.Results.ValidationFailure("configuration", error)));

        var definitionId = request.WorkFlowDefinitionId!.Trim();
        var version = request.AttrConfigVersionId!.Value;
        var user = Caller.From(caller).Id ?? "";
        var now = DateTimeOffset.UtcNow;
        var json = System.Text.Json.JsonSerializer.Serialize(request.Configuration, Json);
        var row = await db.AttributeConfigurations.SingleOrDefaultAsync(x => x.WorkflowDefinitionId == definitionId && x.AttrConfigVersionId == version, ct);
        if (row is null)
            db.AttributeConfigurations.Add(row = new AttributeConfiguration
            {
                WorkflowDefinitionId = definitionId, AttrConfigVersionId = version, ConfigurationJson = json, CreatedAt = now, CreatedBy = user
            });
        else if (row.Frozen) throw new ApiException(409, $"Attribute configuration version {version} is frozen; save a new version.");
        else
        {
            row.ConfigurationJson = json;
            row.Revision++;
            row.UpdatedAt = now;
            row.UpdatedBy = user;
        }
        await db.SaveChangesAsync(ct); // two first saves of one version race on the unique index: the loser gets 409
        return new(row.AttrConfigVersionId, row.Status, row.Revision, row.CreatedAt, row.CreatedBy, row.UpdatedAt, row.UpdatedBy);
    }

    /// <summary>One version's attributes; 409 when the version does not exist.</summary>
    public async Task<AttributeConfigurationPayload> GetPayloadAsync(string workflowDefinitionId, int version, CancellationToken ct) =>
        await FindPayloadAsync(workflowDefinitionId, version, ct)
        ?? throw new ApiException(409, $"Attribute configuration version {version} of '{workflowDefinitionId}' does not exist.");

    /// <summary>One version's attributes, or null when the version does not exist.</summary>
    public async Task<AttributeConfigurationPayload?> FindPayloadAsync(string workflowDefinitionId, int version, CancellationToken ct)
    {
        var json = await db.AttributeConfigurations.AsNoTracking()
            .Where(x => x.WorkflowDefinitionId == workflowDefinitionId && x.AttrConfigVersionId == version)
            .Select(x => x.ConfigurationJson).SingleOrDefaultAsync(ct);
        return json is null ? null : System.Text.Json.JsonSerializer.Deserialize<AttributeConfigurationPayload>(json, Json);
    }

    /// <summary>The definition's versions, oldest first, with their status; only attr_config_version_id when given.
    /// No attributes: configuration_json is never read, so the list stays small however large the configurations are.</summary>
    public async Task<AttributeConfigurationVersionDto[]> GetVersionsAsync(GetAttributeConfigurationRequest request, CancellationToken ct)
    {
        var definitionId = request.WorkFlowDefinitionId?.Trim();
        if (string.IsNullOrEmpty(definitionId)) throw new ApiException(400, "work_flow_definition_id is required.");

        return await db.AttributeConfigurations.AsNoTracking()
            .Where(x => x.WorkflowDefinitionId == definitionId
                && (request.AttrConfigVersionId == null || x.AttrConfigVersionId == request.AttrConfigVersionId))
            .OrderBy(x => x.AttrConfigVersionId)
            .Select(x => new AttributeConfigurationVersionDto(x.AttrConfigVersionId, x.Status, x.Revision,
                x.CreatedAt, x.CreatedBy, x.UpdatedAt, x.UpdatedBy))
            .ToArrayAsync(ct);
    }
}
