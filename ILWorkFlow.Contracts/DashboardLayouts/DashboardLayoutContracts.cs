namespace ILWorkFlow.Contracts.DashboardLayouts;

/// <summary>One dashboard attribute and its place beside each task.</summary>
public sealed record DashboardColumn(int Sequence, string? AttributeKey, string? DisplayName);

/// <summary>Body of POST /api/v1/dashboard-layouts/save: the version's dashboard attributes, each once, in the new order.
/// display_name is ignored: it always comes from the attribute configuration.</summary>
public sealed record SaveDashboardLayoutRequest(string? WorkflowDefinitionId, int? AttributeVersionId, IReadOnlyList<DashboardColumn>? DashboardConfig);

/// <summary>Body of POST /api/v1/dashboard-layouts/get.</summary>
public sealed record GetDashboardLayoutRequest(string? WorkflowDefinitionId, int? AttributeVersionId);
