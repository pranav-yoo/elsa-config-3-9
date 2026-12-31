using ILWorkFlow.Contracts.WorkFlow.Attributes;
namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Attribute configuration versions and their saved dashboard layouts.</summary>
public interface IDashboardLayoutInfra
{
    /// <summary>The version's status and attributes, or null when the version does not exist.</summary>
    Task<(string Status, AttributeConfigurationPayload Payload)?> FindConfigurationAsync(string workflowDefinitionId, int version, CancellationToken ct);

    /// <summary>The saved key order, or null when none is saved.</summary>
    Task<IReadOnlyList<string>?> FindKeysAsync(string workflowDefinitionId, int version, CancellationToken ct);

    /// <summary>The saved key order of each of these versions that has one, in one query.</summary>
    Task<IReadOnlyDictionary<(string, int), IReadOnlyList<string>>> KeysAsync(IReadOnlyCollection<(string DefinitionId, int Version)> versions, CancellationToken ct);

    Task SaveAsync(string workflowDefinitionId, int version, IReadOnlyList<string> keys, string by, CancellationToken ct);
}
