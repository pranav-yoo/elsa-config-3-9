using System.Text.Json;
using IlWorkflow.Contracts.AttributeConfigurations;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.AttributeConfigurations;

/// <summary>Reads attribute configuration versions (POST /api/v1/attribute-configurations/get and /get-version).</summary>
public sealed class AttributeConfigurationService(ApplicationDbContext db)
{
    /// <summary>Every version of the definition's attribute configuration, oldest first, with its status. No attributes:
    /// configuration_json is never read, so the list stays small however large the configurations are.</summary>
    public async Task<AttributeConfigurationVersionDto[]> ListAsync(GetAttributeConfigurationRequest request, CancellationToken ct)
    {
        var definitionId = RequireDefinitionId(request);
        return await db.AttributeConfigurations.AsNoTracking()
            .Where(x => x.WorkflowDefinitionId == definitionId)
            .OrderBy(x => x.AttrConfigVersionId)
            .Select(x => new AttributeConfigurationVersionDto(x.AttrConfigVersionId, x.Status, x.Frozen, x.Revision,
                x.CreatedAt, x.CreatedBy, x.UpdatedAt, x.UpdatedBy))
            .ToArrayAsync(ct);
    }

    /// <summary>One version with its sections and attributes. 404 when it does not exist.</summary>
    public async Task<AttributeConfigurationDto> GetVersionAsync(GetAttributeConfigurationRequest request, CancellationToken ct)
    {
        var definitionId = RequireDefinitionId(request);
        if (request.AttrConfigVersionId is not { } version) throw new ApiException(400, "attr_config_version_id is required.");

        var row = await db.AttributeConfigurations.AsNoTracking()
                      .SingleOrDefaultAsync(x => x.WorkflowDefinitionId == definitionId && x.AttrConfigVersionId == version, ct)
                  ?? throw new ApiException(404, $"Attribute configuration version {version} of '{definitionId}' does not exist.");
        return new AttributeConfigurationDto(row.Id, row.WorkflowDefinitionId, row.AttrConfigVersionId, row.Revision, row.Frozen,
            row.Status, JsonSerializer.Deserialize<JsonElement>(row.ConfigurationJson), row.CreatedAt, row.CreatedBy,
            row.UpdatedAt, row.UpdatedBy);
    }

    private static string RequireDefinitionId(GetAttributeConfigurationRequest request) =>
        request.WorkFlowDefinitionId?.Trim() is { Length: > 0 } id ? id : throw new ApiException(400, "work_flow_definition_id is required.");
}
