using System.Text.Json;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Infrastructure.Persistence;
using ILWorkFlow.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.Services;

public sealed class DashboardLayoutInfra(WorkFlowDbContext db) : IDashboardLayoutInfra
{
    public async Task<(string Status, AttributeConfigurationPayload Payload)?> FindConfigurationAsync(string workflowDefinitionId, int version, CancellationToken ct)
    {
        var row = await db.AttributeConfigurations.AsNoTracking()
            .Where(x => x.WorkflowDefinitionId == workflowDefinitionId && x.AttrConfigVersionId == version)
            .Select(x => new { x.Status, x.ConfigurationJson }).SingleOrDefaultAsync(ct);
        return row is null ? null : (row.Status, JsonSerializer.Deserialize<AttributeConfigurationPayload>(row.ConfigurationJson, AttributeConfigurationLookup.Json)!);
    }

    public async Task<IReadOnlyList<string>?> FindKeysAsync(string workflowDefinitionId, int version, CancellationToken ct) =>
        await db.DashboardLayouts.AsNoTracking()
            .Where(x => x.WorkflowDefinitionId == workflowDefinitionId && x.AttrConfigVersionId == version)
            .Select(x => x.AttributeKeys).SingleOrDefaultAsync(ct);

    public async Task SaveAsync(string workflowDefinitionId, int version, IReadOnlyList<string> keys, string by, CancellationToken ct)
    {
        var row = await db.DashboardLayouts.FindAsync([workflowDefinitionId, version], ct);
        if (row is null) db.DashboardLayouts.Add(row = new DashboardLayoutRecord { WorkflowDefinitionId = workflowDefinitionId, AttrConfigVersionId = version });
        row.AttributeKeys = [.. keys];
        row.UpdatedBy = by;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}
