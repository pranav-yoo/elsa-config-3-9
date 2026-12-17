using System.Text.Json.Serialization;

namespace ILWorkFlow.Contracts.WorkflowConfigurations.Requests;

/// <summary>
/// One save contract for every configuration write. Unmapped members are rejected so a retired field such as
/// <c>definition_id</c> or <c>id</c> returns 400 instead of silently creating an unrelated definition.
/// <list type="bullet">
/// <item>No <c>workflow_definition_id</c>: create a new definition with a generated ID and its first version.</item>
/// <item><c>workflow_definition_id</c> only: create that definition, or, once its latest version is published, its next
/// version (409 while a draft version exists: update that one).</item>
/// <item>Both IDs: update that draft version.</item>
/// </list>
/// <c>attr_config_version_id</c>: the attribute configuration version (of the same definition) this version uses. Saving fails
/// unless every declared attribute is applicable_in_workflow in it; workflow instances store their data against it.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveConfigurationRequest(
    string? WorkflowDefinitionId,
    int? WorkflowVersion,
    WorkflowSetupRequest Configuration,
    int? AttrConfigVersionId = null);

/// <summary><c>workflow_version</c> is optional: omit it to read the latest version of the definition.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GetConfigurationRequest(string? WorkflowDefinitionId, int? WorkflowVersion);

/// <summary>Body of workflow-configurations/validate, /publish and /unpublish: the version to act on.</summary>
public sealed record ConfigurationVersionRequest(
    [System.ComponentModel.DataAnnotations.Required] string? WorkflowDefinitionId,
    [System.ComponentModel.DataAnnotations.Required] int? WorkflowVersion);

/// <summary>The "configuration" object of a save request: first stage, stages, optional monitor/requester groups and ticket
/// attributes. attr_config_version_id is not part of it: it sits next to workflow_definition_id.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowSetupRequest(string StartStage, StageDefinition[] Stages, string[]? MonitorGroups = null,
    string[]? RequesterGroups = null, AttributeDefinition[]? Attributes = null)
{
    public WorkflowSetup ToSetup() => new(StartStage, Stages, MonitorGroups, RequesterGroups, Attributes);
}
