using System.Text.Json.Serialization;

namespace ILWorkFlow.Contracts.WorkflowConfigurations.Requests;

/// <summary>
/// One save contract for every configuration write. Unmapped members are rejected so a retired field such as
/// <c>definition_id</c> or <c>id</c> returns 400 instead of silently creating an unrelated definition.
/// <list type="bullet">
/// <item>No <c>workflow_definition_id</c>: create a new definition with a generated ID and its first version.</item>
/// <item><c>workflow_definition_id</c> only: create that definition, or, once its latest version is published, its next
/// version (400 while a draft version exists: update that one).</item>
/// <item>Both IDs: update that draft version.</item>
/// </list>
/// <c>attr_config_version_id</c> (required): the attribute configuration version (of the same definition) this version uses.
/// Its applicable_in_workflow attributes become the workflow's attributes (what tickets route on and rules test); workflow
/// instances store their data against it.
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

/// <summary>Body of workflow-configurations/validate, /publish, /unpublish and /update-state: the version to act on.</summary>
public sealed record ConfigurationVersionRequest(
    [System.ComponentModel.DataAnnotations.Required] string? WorkflowDefinitionId,
    [System.ComponentModel.DataAnnotations.Required] int? WorkflowVersion);

/// <summary>The "configuration" object of a save request: first stage, stages, optional monitor/requester groups. The workflow's
/// attributes come from the attribute configuration (attr_config_version_id).</summary>
/// <param name="Attributes">Accepted, whatever it holds, so the configuration of a get can be sent back as it is; never used.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowSetupRequest(string StartStage, StageDefinition[] Stages, string[]? MonitorGroups = null,
    string[]? RequesterGroups = null, System.Text.Json.JsonElement? Attributes = null)
{
    public WorkflowSetup ToSetup(AttributeDefinition[] attributes) => new(StartStage, Stages, MonitorGroups, RequesterGroups, attributes);
}
