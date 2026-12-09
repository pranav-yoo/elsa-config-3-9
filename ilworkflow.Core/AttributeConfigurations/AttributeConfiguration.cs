namespace IlWorkflow.Core.AttributeConfigurations;

/// <summary>
/// Database row (il_workflow.attribute_configuration) for ONE version of a workflow definition's attribute configuration.
/// A workflow configuration version points at one of these through WorkflowSetup.AttrConfigVersionId.
/// </summary>
public sealed class AttributeConfiguration
{
    public long Id { get; set; }
    public string WorkflowDefinitionId { get; set; } = "";
    /// <summary>1, 2, 3… within one workflow definition.</summary>
    public int AttrConfigVersionId { get; set; }
    public long Revision { get; set; } = 1;
    public bool Frozen { get; set; }
    /// <summary>The version's state, for example Draft, Active or Inactive.</summary>
    public string Status { get; set; } = "Active";
    /// <summary>The AttributeConfigurationPayload as snake_case JSON.</summary>
    public string ConfigurationJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    /// <summary>The caller's user id.</summary>
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
