using System.Text.Json;

namespace IlWorkflow.Contracts.AttributeConfigurations;

// Copied as-is from the attribute-configuration API this code will merge into; keep names in step with it.

public record SaveAttributeConfigurationRequest
{
    public string? WorkFlowDefinitionId { get; init; }
    public int? AttrConfigVersionId { get; init; }
    public AttributeConfigurationPayload? Configuration { get; init; }
}

public record GetAttributeConfigurationRequest
{
    public string? WorkFlowDefinitionId { get; init; }
    public int? AttrConfigVersionId { get; init; }
}

public record AttributeConfigurationDto(
    long Id,
    string WorkFlowDefinitionId,
    int AttrConfigVersionId,
    long Revision,
    bool Frozen,
    string Status,
    JsonElement Configuration,
    DateTimeOffset? CreatedAt,
    string CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy);

/// <summary>One entry of the version list: the version and its state, without its attributes.</summary>
public record AttributeConfigurationVersionDto(
    int AttrConfigVersionId,
    string Status,
    bool Frozen,
    long Revision,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy);

/// <summary>What attribute_configuration.configuration_json holds.</summary>
public record AttributeConfigurationPayload(
    IReadOnlyList<AttributeConfigurationSection> Section);

public record AttributeConfigurationSection(
    int SectionSequence,
    string? SectionCode,
    string? SectionTitle,
    string? SectionDescription,
    IReadOnlyList<AttributeConfigurationAttribute> Attributes,
    IReadOnlyList<AttributeConfigurationSubSection>? SubSection);

public record AttributeConfigurationSubSection(
    int SubSectionSequence,
    string? SubSectionCode,
    string? SubSectionTitle,
    string? SubSectionDescription,
    string? SubSectionType,
    IReadOnlyList<AttributeConfigurationAttribute> Attributes);

public record DefaultValueConfiguration(
    string? Mode,
    string? Value,
    RoundingConfiguration? Round);

public record RoundingConfiguration(
    decimal? Scale,
    string? Mode,
    bool IsEditable);

public record AttributeConfigurationAttribute(
    int Sequence,
    string? AttributeKey,
    string? DisplayName,
    string? DataType,
    bool? IsMandatory,
    IReadOnlyList<string>? DependantAttributes,
    DefaultValueConfiguration? DefaultValue,
    bool? IsSearchable,
    bool? IsIndexed,
    int? MaxLength,
    string? RegexExpression,
    string? MasterCode,
    string? Status,
    bool? ApplicableInWorkflow,
    bool? OnlyForSystem,
    bool? ForDashboard);
