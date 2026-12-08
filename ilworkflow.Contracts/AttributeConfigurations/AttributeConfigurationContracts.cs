using System.Text.Json;
using System.Text.Json.Serialization;

namespace IlWorkflow.Contracts.AttributeConfigurations;

/// <summary>
/// Inserts the next attribute version of a workflow definition (POST /api/v1/attribute-configurations).
/// Versions are append-only: there is no update, so <c>attribute_version_id</c> is never sent, only returned.
/// Unmapped members are rejected (400) so a client cannot believe it edited an existing version.
/// </summary>
/// <param name="WorkflowDefinitionId">The workflow definition these attributes belong to. It need not exist yet.</param>
/// <param name="Configuration">The attribute configuration (sections, subsections, attributes) as one JSON object, stored as sent.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateAttributeVersionRequest(string? WorkflowDefinitionId, JsonElement? Configuration);

/// <summary>One stored attribute version.</summary>
/// <param name="AttributeVersionId">Server-generated; a workflow configuration will refer to this id.</param>
/// <param name="AttributeVersion">1, 2, 3 ... per workflow definition.</param>
public sealed record AttributeVersionResponse(
    string AttributeVersionId, string WorkflowDefinitionId, int AttributeVersion, DateTimeOffset CreatedAt, JsonElement Configuration);
