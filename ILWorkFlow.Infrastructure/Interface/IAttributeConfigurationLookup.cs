using ILWorkFlow.Contracts.WorkFlow.Attributes;
namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>
/// Reads one attribute configuration version for the workflow engine. The office attribute configuration API owns
/// saving and listing them; the engine only reads.
/// </summary>
public interface IAttributeConfigurationLookup
{
    /// <summary>One version's attributes; 400 when the version does not exist.</summary>
    Task<AttributeConfigurationPayload> GetPayloadAsync(string workflowDefinitionId, int version, CancellationToken ct);

    /// <summary>One version's attributes, or null when the version does not exist.</summary>
    Task<AttributeConfigurationPayload?> FindPayloadAsync(string workflowDefinitionId, int version, CancellationToken ct);

    /// <summary>The attributes of each of these versions that exists, in one query.</summary>
    Task<IReadOnlyDictionary<(string, int), AttributeConfigurationPayload>> PayloadsAsync(IReadOnlyCollection<(string DefinitionId, int Version)> versions, CancellationToken ct);
}
