using ILWorkFlow.Contracts.WorkFlow.Attributes;
namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>Development only: lets the samples create the attribute configuration the office API would normally save.
/// Not copied to the office (see MIGRATION.md).</summary>
public interface IDevAttributeConfigurationSeed
{
    /// <summary>Inserts or replaces one version, keyed by workflow definition id and version.</summary>
    Task SaveAsync(SaveAttributeConfigurationRequest request, string by, CancellationToken ct);
}
