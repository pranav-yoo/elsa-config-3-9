using System.Text.Json;
using System.Text.Json.Serialization;
using ILWorkFlow.Contracts.SharedContracts;

namespace ILWorkFlow.Contracts.WorkFlow.Attributes;

// The office file (Contracts/WorkFlow/AttributeConfigurationContracts.cs), kept here so this repo builds. Do not copy it.

public record SaveAttributeConfigurationRequest
{
    public string? WorkFlowDefinitionId { get; init; }

    public int? AttrConfigVersionId { get; init; }

    public string? Status { get; init; }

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
    JsonElement Configuration,
    DateTimeOffset? CreatedAt,
    string CreatedBy,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy);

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
    bool? ForDashboard,
    int? MinLength,
    int? MaxLength,
    string? Precision,
    string? RangeExpression,
    string? MasterCode,
    bool? ApplicableInWorkflow,
    bool? OnlyForSystem);
