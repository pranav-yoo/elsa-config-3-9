using System.Text.Json;

namespace ILWorkFlow.Infrastructure.Interface;

/// <summary>
/// Writes a workflow instance's audit row (stage_submissions) and, on a submit, its search rows (instance_search_index).
/// With Kafka off (Kafka:Enabled false) the caller adds them inside its own transaction; with Kafka on it publishes one
/// <see cref="AuditMessage"/> after the step and the audit consumer writes them, with the same <see cref="AddAsync"/>.
/// </summary>
public interface IAuditInfra
{
    /// <summary>Kafka:Enabled: the audit and search rows travel through Kafka instead of being written in the save.</summary>
    bool UsesKafka { get; }

    /// <summary>Adds <paramref name="submission"/> (tracked, so later changes to it are saved too) and, when
    /// <paramref name="replaceIndex"/>, replaces the instance's search rows with its payload's searchable values. Does not save.</summary>
    Task AddAsync(StageSubmission submission, string workflowDefinitionId, int attributeConfigVersion, bool replaceIndex, CancellationToken ct);

    /// <summary>With Kafka on: publishes the step; when Kafka cannot be reached, writes it directly (logged). With Kafka off:
    /// nothing, the save already wrote it.</summary>
    Task PublishAsync(AuditMessage message, CancellationToken ct);

    /// <summary>Stores a published step once (a repeated message is skipped): what the audit consumer runs.</summary>
    Task WriteAsync(AuditMessage message, CancellationToken ct);
}

/// <summary>One workflow-instance step as published to Kafka (key: instance_number, so one instance's steps stay in order).</summary>
public sealed record AuditMessage(
    string InstanceNumber,
    int RowVersion,
    string WorkflowDefinitionId,
    int AttributeConfigVersion,
    string? StageKey,
    string[]? NextStageKeys,
    string Action,
    string? Remark,
    string SubmittedBy,
    string? SubmittedByGroup,
    string Payload,
    string ElsaSyncStatus,
    DateTimeOffset CreatedAt,
    bool ReplaceIndex)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static AuditMessage From(StageSubmission submission, WorkflowInstanceRecord row, bool replaceIndex) => new(
        submission.InstanceNumber, submission.RowVersion ?? row.RowVersion, row.WorkFlowDefinitionId, row.AttributeConfigVersion,
        submission.SubmissionStageKey, submission.NextStageKeys, submission.SubmissionAction, submission.SubmissionRemark,
        submission.SubmittedBy, submission.SubmittedByGroup, submission.SubmittedPayload, submission.ElsaSyncStatus, submission.CreatedAt,
        replaceIndex);

    public StageSubmission ToSubmission() => new()
    {
        InstanceNumber = InstanceNumber, RowVersion = RowVersion, SubmissionStageKey = StageKey, NextStageKeys = NextStageKeys,
        SubmissionAction = Action, SubmissionRemark = Remark, SubmittedBy = SubmittedBy, SubmittedByGroup = SubmittedByGroup,
        SubmittedPayload = Payload, ElsaSyncStatus = ElsaSyncStatus, CreatedAt = CreatedAt
    };

    public string Serialize() => JsonSerializer.Serialize(this, Json);

    public static AuditMessage Deserialize(string json) =>
        JsonSerializer.Deserialize<AuditMessage>(json, Json) ?? throw new JsonException("An audit message is required.");
}
