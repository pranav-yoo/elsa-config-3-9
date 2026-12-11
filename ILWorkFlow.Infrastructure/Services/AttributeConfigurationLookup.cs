using System.Text.Json;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ILWorkFlow.Infrastructure.Services;

/// <summary>Reads the office attribute_configuration rows; configuration_json is the office's snake_case JSON.</summary>
public sealed class AttributeConfigurationLookup(ApplicationDbContext db) : IAttributeConfigurationLookup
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
            .Where(x => x.WorkFlowDefinitionId == workflowDefinitionId && x.AttrConfigVersionId == version)
            .Select(x => x.ConfigurationJson).SingleOrDefaultAsync(ct);
        return json is null ? null : JsonSerializer.Deserialize<AttributeConfigurationPayload>(json, Json);
    }
}
