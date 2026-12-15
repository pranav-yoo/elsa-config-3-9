using System.Text.Json;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Infrastructure.Persistence;
using ILWorkFlow.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.Services;

public sealed class DevAttributeConfigurationSeed(WorkFlowDbContext db) : IDevAttributeConfigurationSeed
{
    public async Task SaveAsync(SaveAttributeConfigurationRequest request, string by, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.WorkFlowDefinitionId) || request.AttrConfigVersionId is not > 0 || request.Configuration is null)
            throw Errors.Validation("work_flow_definition_id, attr_config_version_id (> 0) and configuration are required.");

        var row = await db.AttributeConfigurations.SingleOrDefaultAsync(
            x => x.WorkFlowDefinitionId == request.WorkFlowDefinitionId && x.AttrConfigVersionId == request.AttrConfigVersionId, ct);
        if (row is null)
            db.AttributeConfigurations.Add(row = new AttributeConfiguration
            {
                WorkFlowDefinitionId = request.WorkFlowDefinitionId, AttrConfigVersionId = request.AttrConfigVersionId.Value,
                CreatedAt = DateTimeOffset.UtcNow, CreatedBy = by,
            });
        else
        {
            row.Revision++;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = by;
        }
        row.Status = string.IsNullOrWhiteSpace(request.Status) ? "ACTIVE" : request.Status;
        row.ConfigurationJson = JsonSerializer.Serialize(request.Configuration, AttributeConfigurationLookup.Json);
        await db.SaveChangesAsync(ct);
    }
}
