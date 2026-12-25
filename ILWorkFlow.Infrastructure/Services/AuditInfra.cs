using System.Text.Json;
using Confluent.Kafka;
using ILWorkFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ILWorkFlow.Infrastructure.Services;

/// <summary>The "Kafka" settings. Client holds extra librdkafka settings (for example security.protocol, sasl.username),
/// kept in Confidential.json or user secrets, never in git.</summary>
public sealed class KafkaOptions
{
    public bool Enabled { get; set; }
    public string BootstrapServers { get; set; } = "";
    public string Topic { get; set; } = "ilworkflow-audit";
    public string GroupId { get; set; } = "ilworkflow-audit";
    public Dictionary<string, string> Client { get; set; } = [];
}

public sealed class AuditInfra(WorkFlowDbContext db, IWorkflowInstanceInfra instances, IAttributeConfigurationLookup attributeConfigurations,
    IOptions<KafkaOptions> options, AuditProducer producer, ILogger<AuditInfra> logger) : IAuditInfra
{
    public bool UsesKafka => options.Value.Enabled;

    public async Task AddAsync(StageSubmission submission, string workflowDefinitionId, int attributeConfigVersion, bool replaceIndex, CancellationToken ct)
    {
        instances.AddSubmission(submission);
        if (!replaceIndex) return;
        var configuration = await attributeConfigurations.GetPayloadAsync(workflowDefinitionId, attributeConfigVersion, ct);
        var data = JsonSerializer.Deserialize<IReadOnlyList<InstanceSection>>(submission.SubmittedPayload, AttributeConfigurationLookup.Json);
        await instances.ReplaceSearchRowsAsync(submission.InstanceNumber, workflowDefinitionId, InstanceData.Attributes(configuration),
            InstanceData.Values(data), ct);
    }

    public async Task PublishAsync(AuditMessage message, CancellationToken ct)
    {
        if (!UsesKafka) return;
        try
        {
            await producer.SendAsync(message, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The step is already committed: keep its audit by writing it here, as with Kafka off.
            logger.LogWarning(exception, "Publishing the audit of {InstanceNumber} (row version {RowVersion}) to Kafka failed; writing it directly.",
                message.InstanceNumber, message.RowVersion);
            await WriteAsync(message, CancellationToken.None);
        }
    }

    public async Task WriteAsync(AuditMessage message, CancellationToken ct)
    {
        if (await db.StageSubmissions.AnyAsync(x => x.InstanceNumber == message.InstanceNumber && x.RowVersion == message.RowVersion, ct)) return;
        // A later submit already stored (its message came first, or the fallback wrote it) holds the newer search values.
        var replaceIndex = message.ReplaceIndex && !await db.StageSubmissions.AnyAsync(x => x.InstanceNumber == message.InstanceNumber
            && x.RowVersion > message.RowVersion && x.SubmissionAction == WorkflowInstanceInfra.SubmitAction, ct);
        // One transaction: replacing the search rows deletes them first, which must not stay done if the save fails.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await AddAsync(message.ToSubmission(), message.WorkflowDefinitionId, message.AttributeConfigVersion, replaceIndex, ct);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // The same step was stored at the same moment (a repeated message): one copy is enough; nothing of this one is kept.
            await transaction.RollbackAsync(CancellationToken.None);
        }
    }
}

/// <summary>The Kafka producer, built on first use (only when Kafka:Enabled), shared by every request.</summary>
public sealed class AuditProducer(IOptions<KafkaOptions> options) : IDisposable
{
    private readonly Lazy<IProducer<string, string>> producer = new(() => new ProducerBuilder<string, string>(
        new ProducerConfig(new ClientConfig(options.Value.Client)) { BootstrapServers = options.Value.BootstrapServers, MessageTimeoutMs = 5000 }).Build());

    public Task SendAsync(AuditMessage message, CancellationToken ct) =>
        producer.Value.ProduceAsync(options.Value.Topic, new Message<string, string> { Key = message.InstanceNumber, Value = message.Serialize() }, ct);

    public void Dispose()
    {
        if (producer.IsValueCreated) producer.Value.Dispose();
    }
}
