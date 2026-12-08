using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.WorkflowConfigurations.Requests;

/// <summary>
/// One save contract for every configuration write. Unmapped members are rejected so a retired field such as
/// <c>definition_id</c> or <c>id</c> returns 400 instead of silently creating an unrelated definition.
/// <list type="bullet">
/// <item>No <c>workflow_definition_id</c>: create a new definition with a generated ID and its first version.</item>
/// <item><c>workflow_definition_id</c> only: create that definition (409 if it exists).</item>
/// <item>Both IDs: update that draft version.</item>
/// </list>
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveConfigurationRequest(
    string? WorkflowDefinitionId,
    int? WorkflowVersion,
    WorkflowSetupRequest Configuration);

/// <summary><c>workflow_version</c> is optional: omit it to read the latest version of the definition.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GetConfigurationRequest(string? WorkflowDefinitionId, int? WorkflowVersion);

/// <summary>
/// The "configuration" object of a save request: first stage, stages, optional supervisor/observer groups, ticket attributes
/// and the attribute configuration version (<c>attribute_version_id</c>) they come from.
/// </summary>
public sealed record WorkflowSetupRequest(string StartStage, StageDefinition[] Stages, string[]? SupervisorGroups = null,
    string[]? ObserverGroups = null, AttributeDefinition[]? Attributes = null, string? AttributeVersionId = null)
{
    public WorkflowSetup ToSetup() => new(StartStage, Stages, SupervisorGroups, ObserverGroups, Attributes, AttributeVersionId);
}
