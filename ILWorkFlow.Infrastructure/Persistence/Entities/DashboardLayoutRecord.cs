namespace ILWorkFlow.Infrastructure.Persistence.Entities;

/// <summary>A saved dashboard layout: one attribute configuration version's dashboard attribute keys, in order.</summary>
public sealed class DashboardLayoutRecord
{
    public string WorkFlowDefinitionId { get; set; } = "";
    public int AttrConfigVersionId { get; set; }
    public List<string> AttributeKeys { get; set; } = [];
    public string UpdatedBy { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }
}
