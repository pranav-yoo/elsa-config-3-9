using ILWorkFlow.Contracts.WorkFlow.Attributes;

namespace ILWorkFlow.Core.WorkflowConfigurations;

/// <summary>
/// Reads one attribute configuration version for the workflow engine. The office attribute configuration API owns
/// saving and listing them; the engine only reads.
/// </summary>
public interface IAttributeConfigurationLookup
{
    /// <summary>One version's attributes; 409 when the version does not exist.</summary>
    Task<AttributeConfigurationPayload> GetPayloadAsync(string workflowDefinitionId, int version, CancellationToken ct);

    /// <summary>One version's attributes, or null when the version does not exist.</summary>
    Task<AttributeConfigurationPayload?> FindPayloadAsync(string workflowDefinitionId, int version, CancellationToken ct);
}
