using IlWorkflow.Contracts.AttributeConfigurations;
using IlWorkflow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IlWorkflow.Infrastructure.AttributeConfigurations;

/// <summary>Reads attribute configuration versions (POST /api/v1/attribute-configurations/get-version).</summary>
public sealed class AttributeConfigurationService(ApplicationDbContext db)
{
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
            .Select(x => new AttributeConfigurationVersionDto(x.AttrConfigVersionId, x.Status, x.Frozen, x.Revision,
                x.CreatedAt, x.CreatedBy, x.UpdatedAt, x.UpdatedBy))
            .ToArrayAsync(ct);
    }
}
