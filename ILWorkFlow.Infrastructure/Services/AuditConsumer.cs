using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ILWorkFlow.Infrastructure.Services;

/// <summary>
/// Reads the audit topic and stores each step (IAuditInfra.WriteAsync). Runs inside the API only when Kafka:Enabled; an office
/// that already consumes the topic elsewhere can delete this file and its one registration in DependencyInjection.
/// An offset is committed only after its step is stored, so a failure retries the same message.
/// </summary>
public sealed class AuditConsumer(IServiceScopeFactory scopes, IOptions<KafkaOptions> options, ILogger<AuditConsumer> logger) : BackgroundService
{
    // Consume blocks its thread, so the loop runs on its own.
    protected override Task ExecuteAsync(CancellationToken stop) => Task.Run(() => RunAsync(stop), stop);

    private async Task RunAsync(CancellationToken stop)
    {
        var settings = options.Value;
        var config = new ConsumerConfig(new ClientConfig(settings.Client))
        {
            BootstrapServers = settings.BootstrapServers, GroupId = settings.GroupId, EnableAutoCommit = false, AutoOffsetReset = AutoOffsetReset.Earliest
        };
        using var consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(settings.Topic);
        try
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    var result = consumer.Consume(stop);
                    await StoreAsync(result, stop);
                    consumer.Commit(result);
                }
                catch (KafkaException exception)
                {
                    // A broker or topic problem (ConsumeException is one): keep the API running and try again shortly.
                    logger.LogError(exception, "Reading the audit topic failed; retrying.");
                    await Task.Delay(TimeSpan.FromSeconds(5), stop);
                }
            }
        }
        catch (OperationCanceledException) { /* the API is stopping */ }
        finally
        {
            consumer.Close();
        }
    }

    /// <summary>Stores one message, retrying every 5 seconds until it is stored (the database may be down). A message that is
    /// not an audit step is logged and skipped.</summary>
    private async Task StoreAsync(ConsumeResult<string, string> result, CancellationToken stop)
    {
        AuditMessage message;
        try { message = AuditMessage.Deserialize(result.Message.Value); }
        catch (JsonException exception)
        {
            logger.LogError(exception, "Skipping an unreadable audit message at {TopicPartitionOffset}.", result.TopicPartitionOffset);
            return;
        }
        while (true)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IAuditInfra>().WriteAsync(message, stop);
                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Storing the audit of {InstanceNumber} (row version {RowVersion}) failed; retrying.", message.InstanceNumber, message.RowVersion);
                await Task.Delay(TimeSpan.FromSeconds(5), stop);
            }
        }
    }
}
