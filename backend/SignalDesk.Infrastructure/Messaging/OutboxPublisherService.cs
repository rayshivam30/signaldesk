using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Infrastructure.Persistence;
using SignalDesk.Infrastructure.Observability;

namespace SignalDesk.Infrastructure.Messaging;

/// <summary>
/// Background service that polls the outbox_messages table and publishes
/// pending messages to the RabbitMQ exchange. Implements the Transactional
/// Outbox pattern: the business transaction writes to outbox atomically;
/// this relay delivers to the broker asynchronously.
///
/// Guarantees:
///   - At-least-once delivery: a message is retried up to MaxRetries times.
///   - Dead-letter: after MaxRetries failures the message is marked "Failed".
///   - Idempotency is the consumer's responsibility.
/// </summary>
public sealed class OutboxPublisherService : BackgroundService
{
    internal const int MaxRetries = 3;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMessageBroker _messageBroker;
    private readonly ILogger<OutboxPublisherService> _logger;
    private readonly OutboxPublisherOptions _options;

    public OutboxPublisherService(
        IServiceScopeFactory scopeFactory,
        IMessageBroker messageBroker,
        ILogger<OutboxPublisherService> logger,
        IOptions<OutboxPublisherOptions> options)
    {
        _scopeFactory = scopeFactory;
        _messageBroker = messageBroker;
        _logger = logger;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Outbox publisher started. Poll interval: {Interval}s, batch size: {BatchSize}",
            _options.PollingIntervalSeconds,
            _options.BatchSize);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Normal shutdown — swallow
            }
            catch (Exception ex)
            {
                SignalDeskTelemetry.WorkerErrors.Add(1, new KeyValuePair<string, object?>("worker", "outbox_publisher"));
                _logger.LogError(ex, "Unexpected error in outbox publisher loop — will retry on next interval");
            }

            await Task.Delay(
                TimeSpan.FromSeconds(_options.PollingIntervalSeconds),
                stoppingToken);
        }

        _logger.LogInformation("Outbox publisher stopped.");
    }

    internal async Task ProcessBatchAsync(CancellationToken cancellationToken)
    {
        using var batchActivity = SignalDeskTelemetry.Activities.StartActivity("outbox process batch", ActivityKind.Internal);
        var stopwatch = Stopwatch.StartNew();
        batchActivity?.SetTag("worker.name", "outbox_publisher");
        // Open a short-lived scope to get a fresh DbContext (scoped lifetime)
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        // Lock claimed rows until their status changes are committed. SKIP LOCKED
        // lets another API replica process a different batch without duplicate work.
        // Email request events belong exclusively to OutboxEmailWorker.
        var pendingQuery = db.OutboxMessages
            .IgnoreQueryFilters()
            .Where(m => m.Status == "Pending" && m.RetryCount < MaxRetries &&
                        m.EventType != "TicketReplyEmailRequested" && m.EventType != "AccountEmailRequested");
        SignalDeskTelemetry.SetOutboxPending(await pendingQuery.LongCountAsync(cancellationToken));
        List<SignalDesk.Domain.Entities.OutboxMessage> pending;
        if (transaction is not null)
        {
            var lockedIds = await db.Database.SqlQuery<Guid>($"""
                SELECT "Id" AS "Value" FROM outbox_messages
                WHERE "Status" = 'Pending'
                  AND "RetryCount" < {MaxRetries}
                  AND "EventType" NOT IN ('TicketReplyEmailRequested', 'AccountEmailRequested')
                ORDER BY "CreatedAt"
                LIMIT {_options.BatchSize}
                FOR UPDATE SKIP LOCKED
                """).ToListAsync(cancellationToken);
            pending = await pendingQuery.Where(message => lockedIds.Contains(message.Id))
                .ToListAsync(cancellationToken);
        }
        else
        {
            pending = await pendingQuery.OrderBy(message => message.CreatedAt)
                .Take(_options.BatchSize).ToListAsync(cancellationToken);
        }

        if (pending.Count == 0)
        {
            SignalDeskTelemetry.WorkerDuration.Record(stopwatch.Elapsed.TotalMilliseconds,
                new KeyValuePair<string, object?>("worker", "outbox_publisher"));
            return;
        }

        _logger.LogDebug("Outbox: processing {Count} pending message(s)", pending.Count);

        var now = DateTimeOffset.UtcNow;

        foreach (var message in pending)
        {
            try
            {
                await _messageBroker.PublishAsync(
                    message.EventType,
                    message.AggregateType,
                    message.AggregateId,
                    message.CorrelationId,
                    message.OrganizationId,
                    message.PayloadJson,
                    cancellationToken,
                    message.TraceParent);
                SignalDeskTelemetry.WorkerItems.Add(1,
                    new KeyValuePair<string, object?>("worker", "outbox_publisher"),
                    new KeyValuePair<string, object?>("outcome", "success"));

                message.Status = "Processed";
                message.ProcessedAt = now;
                message.ErrorMessage = null;

                _logger.LogInformation(
                    "Outbox: published {EventType} [{MessageId}]",
                    message.EventType, message.Id);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Shutdown cancellation is not a broker failure. Leave the
                // message pending so the next process can safely retry it.
                throw;
            }
            catch (Exception ex)
            {
                message.RetryCount++;
                SignalDeskTelemetry.WorkerErrors.Add(1, new KeyValuePair<string, object?>("worker", "outbox_publisher"));
                SignalDeskTelemetry.OutboxMessages.Add(1, new KeyValuePair<string, object?>("outcome", "retry"));
                message.ErrorMessage = ex.Message[..Math.Min(ex.Message.Length, 500)];

                if (message.RetryCount >= MaxRetries)
                {
                    message.Status = "Failed";
                    _logger.LogError(
                        ex,
                        "Outbox: message {MessageId} ({EventType}) moved to Failed after {Retries} retries",
                        message.Id, message.EventType, MaxRetries);
                }
                else
                {
                    _logger.LogWarning(
                        ex,
                        "Outbox: message {MessageId} ({EventType}) failed — retry {Retry}/{MaxRetries}",
                        message.Id, message.EventType, message.RetryCount, MaxRetries);
                }
            }
        }

        // Persist all status changes using the system save path that
        // bypasses the per-request tenant write guard.
        await db.SaveOutboxChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        SignalDeskTelemetry.WorkerDuration.Record(stopwatch.Elapsed.TotalMilliseconds,
            new KeyValuePair<string, object?>("worker", "outbox_publisher"));
    }
}
