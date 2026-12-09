using System.Text.Json;
using IlWorkflow.Contracts.AttributeConfigurations;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.AttributeConfigurations;

/// <summary>Reads attribute configuration versions (POST /api/v1/attribute-configurations/get).</summary>
public sealed class AttributeConfigurationService(ApplicationDbContext db)
{
    /// <summary>Every version of the definition's attribute configuration, oldest first; or only attr_config_version_id when given.</summary>
    public async Task<AttributeConfigurationDto[]> GetAsync(GetAttributeConfigurationRequest request, CancellationToken ct)
    {
        var definitionId = request.WorkFlowDefinitionId?.Trim();
        if (string.IsNullOrEmpty(definitionId)) throw new ApiException(400, "work_flow_definition_id is required.");

        var rows = await db.AttributeConfigurations.AsNoTracking()
            .Where(x => x.WorkflowDefinitionId == definitionId
                && (request.AttrConfigVersionId == null || x.AttrConfigVersionId == request.AttrConfigVersionId))
            .OrderBy(x => x.AttrConfigVersionId)
            .ToListAsync(ct);
        if (request.AttrConfigVersionId is { } version && rows.Count == 0)
            throw new ApiException(404, $"Attribute configuration version {version} of '{definitionId}' does not exist.");

        return [.. rows.Select(row => new AttributeConfigurationDto(row.Id, row.WorkflowDefinitionId, row.AttrConfigVersionId,
            row.Revision, row.Frozen, row.Status, JsonSerializer.Deserialize<JsonElement>(row.ConfigurationJson),
            row.CreatedAt, row.CreatedBy, row.UpdatedAt, row.UpdatedBy))];
    }
}
