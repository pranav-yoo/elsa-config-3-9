using ILWorkFlow.Contracts.AttributeConfigurations;
using ILWorkFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.AttributeConfigurations;

/// <summary>Reads attribute configuration versions (POST /api/v1/attribute-configurations/get-version).</summary>
public sealed class AttributeConfigurationService(ApplicationDbContext db)
{
    /// <summary>How configuration_json is stored: the API's snake_case JSON.</summary>
    public static readonly System.Text.Json.JsonSerializerOptions Json =
        new(System.Text.Json.JsonSerializerDefaults.Web) { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower };

    /// <summary>One version's attributes; 409 when the version does not exist.</summary>
    public async Task<AttributeConfigurationPayload> GetPayloadAsync(string workflowDefinitionId, int version, CancellationToken ct) =>
        await FindPayloadAsync(workflowDefinitionId, version, ct)
        ?? throw new DomainException(ErrorCode.Conflict, $"Attribute configuration version {version} of '{workflowDefinitionId}' does not exist.");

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
        if (string.IsNullOrEmpty(definitionId)) throw Errors.Validation("work_flow_definition_id is required.");

        return await db.AttributeConfigurations.AsNoTracking()
            .Where(x => x.WorkflowDefinitionId == definitionId
                && (request.AttrConfigVersionId == null || x.AttrConfigVersionId == request.AttrConfigVersionId))
            .OrderBy(x => x.AttrConfigVersionId)
            .Select(x => new AttributeConfigurationVersionDto(x.AttrConfigVersionId, x.Status, x.Revision,
                x.CreatedAt, x.CreatedBy, x.UpdatedAt, x.UpdatedBy))
            .ToArrayAsync(ct);
    }
}
