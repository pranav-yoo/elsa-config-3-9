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

    public async Task<IReadOnlyDictionary<(string, int), IReadOnlyList<string>>> KeysAsync(
        IReadOnlyCollection<(string DefinitionId, int Version)> versions, CancellationToken ct)
    {
        // Every pairing of these ids and versions, a few rows too many at worst; the wanted ones are picked here.
        var (ids, numbers) = (versions.Select(v => v.DefinitionId).Distinct().ToList(), versions.Select(v => v.Version).Distinct().ToList());
        var rows = await db.DashboardLayouts.AsNoTracking()
            .Where(x => ids.Contains(x.WorkflowDefinitionId) && numbers.Contains(x.AttrConfigVersionId))
            .Select(x => new { x.WorkflowDefinitionId, x.AttrConfigVersionId, x.AttributeKeys }).ToListAsync(ct);
        return rows.Where(x => versions.Contains((x.WorkflowDefinitionId, x.AttrConfigVersionId)))
            .ToDictionary(x => (x.WorkflowDefinitionId, x.AttrConfigVersionId), x => (IReadOnlyList<string>)x.AttributeKeys);
    }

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
