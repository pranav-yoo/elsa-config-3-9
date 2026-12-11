namespace ILWorkFlow.Infrastructure.Persistence.Entities;

// The office entity (Persistence/Entities/AttributeConfiguration.cs), kept here so this repo builds. Do not copy it.
public class AttributeConfiguration
{
    public long Id { get; set; }
    public string WorkFlowDefinitionId { get; set; } = default!;
    public int AttrConfigVersionId { get; set; }
    public string Status { get; set; } = "ACTIVE";
    public long Revision { get; set; } = 1;
    public bool Frozen { get; set; }
    public string ConfigurationJson { get; set; } = "{}";
    public DateTimeOffset? CreatedAt { get; set; }
    public string CreatedBy { get; set; } = default!;
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
