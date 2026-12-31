using System.Text.Json;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.Services;

/// <summary>Reads the office attribute_configuration rows; configuration_json is the office's snake_case JSON.</summary>
public sealed class AttributeConfigurationLookup(WorkFlowDbContext db) : IAttributeConfigurationLookup
{
    /// <summary>The office's snake_case JSON, also how our workflow instance data is stored.</summary>
    public static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public async Task<AttributeConfigurationPayload> GetPayloadAsync(string workflowDefinitionId, int version, CancellationToken ct) =>
        await FindPayloadAsync(workflowDefinitionId, version, ct)
        ?? throw new DomainException(ErrorCode.Conflict, $"Attribute configuration version {version} of '{workflowDefinitionId}' does not exist.");

    public async Task<AttributeConfigurationPayload?> FindPayloadAsync(string workflowDefinitionId, int version, CancellationToken ct)
    {
        var json = await db.AttributeConfigurations.AsNoTracking()
            .Where(x => x.WorkflowDefinitionId == workflowDefinitionId && x.AttrConfigVersionId == version)
            .Select(x => x.ConfigurationJson).SingleOrDefaultAsync(ct);
        return json is null ? null : JsonSerializer.Deserialize<AttributeConfigurationPayload>(json, Json);
    }

    public async Task<IReadOnlyDictionary<(string, int), AttributeConfigurationPayload>> PayloadsAsync(
        IReadOnlyCollection<(string DefinitionId, int Version)> versions, CancellationToken ct)
    {
        // Every pairing of these ids and versions, a few rows too many at worst; the wanted ones are picked here.
        var (ids, numbers) = (versions.Select(v => v.DefinitionId).Distinct().ToList(), versions.Select(v => v.Version).Distinct().ToList());
        var rows = await db.AttributeConfigurations.AsNoTracking()
            .Where(x => ids.Contains(x.WorkflowDefinitionId) && numbers.Contains(x.AttrConfigVersionId))
            .Select(x => new { x.WorkflowDefinitionId, x.AttrConfigVersionId, x.ConfigurationJson }).ToListAsync(ct);
        return rows.Where(x => versions.Contains((x.WorkflowDefinitionId, x.AttrConfigVersionId)))
            .ToDictionary(x => (x.WorkflowDefinitionId, x.AttrConfigVersionId), x => JsonSerializer.Deserialize<AttributeConfigurationPayload>(x.ConfigurationJson, Json)!);
    }
}
