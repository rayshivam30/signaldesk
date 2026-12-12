using System.Text;
using System.Text.Json;
using System.Diagnostics;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Knowledge.Queries;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Messaging;
using SignalDesk.Infrastructure.Persistence;
using SignalDesk.Infrastructure.Observability;

namespace SignalDesk.Infrastructure.AI;

/// <summary>
/// Background worker that consumes TicketCreated events from RabbitMQ,
/// runs AI triage analysis, and stores an immutable AIRun record.
///
/// Fault tolerance:
///   - Messages are ack'd only on successful Postgres commit.
///   - On failure the message is nack'd with requeue=false (goes to DLQ if configured).
///   - AI provider failures are retried up to MaxAiRetries with exponential back-off;
///     after exhausting retries the AIRun is persisted with Status="Failed" and the
///     message is still ack'd to prevent infinite redelivery.
/// </summary>
public sealed class AiTriageWorker : BackgroundService
{
    private const int MaxAiRetries = 3;
    private const string QueueName = "signaldesk.ai.triage";
    private const string RoutingKey = "Ticket.TicketCreated";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAiAnalysisService _aiService;
    private readonly ILogger<AiTriageWorker> _logger;
    private readonly RabbitMqOptions _rabbitOptions;

    private IConnection? _connection;
    private IChannel? _channel;

    public AiTriageWorker(
        IServiceScopeFactory scopeFactory,
        IAiAnalysisService aiService,
        ILogger<AiTriageWorker> logger,
        IOptions<RabbitMqOptions> rabbitOptions)
    {
        _scopeFactory = scopeFactory;
        _aiService = aiService;
        _logger = logger;
        _rabbitOptions = rabbitOptions.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("AI Triage Worker starting");

        try
        {
            await SetupConsumerAsync(stoppingToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AI Triage Worker failed to start consumer — worker will not process messages");
            return;
        }

        // Keep alive until cancellation
        await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        _logger.LogInformation("AI Triage Worker stopping");
        await CleanupAsync();
    }

    private async Task SetupConsumerAsync(CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _rabbitOptions.Host,
            Port = _rabbitOptions.Port,
            UserName = _rabbitOptions.Username,
            Password = _rabbitOptions.Password,
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
        };

        _connection = await factory.CreateConnectionAsync("SignalDesk.AiTriageWorker", cancellationToken);
        _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);

        // Declare the exchange (idempotent)
        await _channel.ExchangeDeclareAsync(
            exchange: _rabbitOptions.ExchangeName,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        // Declare the durable queue bound to the TicketCreated routing key
        await _channel.QueueDeclareAsync(
            queue: QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);

        await _channel.QueueBindAsync(
            queue: QueueName,
            exchange: _rabbitOptions.ExchangeName,
            routingKey: RoutingKey,
            cancellationToken: cancellationToken);

        // Process one message at a time to avoid overwhelm
        await _channel.BasicQosAsync(0, prefetchCount: 1, global: false, cancellationToken: cancellationToken);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += OnMessageReceivedAsync;

        await _channel.BasicConsumeAsync(
            queue: QueueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: cancellationToken);

        _logger.LogInformation(
            "AI Triage Worker consuming from queue '{Queue}' on exchange '{Exchange}'",
            QueueName, _rabbitOptions.ExchangeName);
    }

    private async Task OnMessageReceivedAsync(object sender, BasicDeliverEventArgs ea)
    {
        var body = Encoding.UTF8.GetString(ea.Body.Span);
        _logger.LogDebug("AI triage received message: {DeliveryTag}", ea.DeliveryTag);
        ActivityContext? parent = null;
        if (ea.BasicProperties.Headers?.TryGetValue("traceparent", out var traceHeader) == true)
        {
            var traceParent = traceHeader switch
            {
                byte[] bytes => Encoding.UTF8.GetString(bytes),
                string text => text,
                _ => null
            };
            if (ActivityContext.TryParse(traceParent, null, out var parsed)) parent = parsed;
        }
        var correlationId = ea.BasicProperties.Headers?.TryGetValue("correlation_id", out var correlationHeader) == true
            ? correlationHeader switch
            {
                byte[] bytes => Encoding.UTF8.GetString(bytes),
                string text => text,
                _ => null
            }
            : null;
        using var activity = SignalDeskTelemetry.Activities.StartActivity(
            "ai triage consume", ActivityKind.Consumer, parent ?? default);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", QueueName);
        activity?.SetTag("correlation.id", correlationId);
        using var logScope = _logger.BeginScope(new Dictionary<string, object?>
        {
            ["CorrelationId"] = correlationId ?? string.Empty
        });
        var workerStopwatch = Stopwatch.StartNew();

        try
        {
            await ProcessMessageAsync(body, CancellationToken.None);
            await _channel!.BasicAckAsync(ea.DeliveryTag, multiple: false);
            SignalDeskTelemetry.WorkerItems.Add(1,
                new KeyValuePair<string, object?>("worker", "ai_triage"),
                new KeyValuePair<string, object?>("outcome", "success"));
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            SignalDeskTelemetry.WorkerErrors.Add(1, new KeyValuePair<string, object?>("worker", "ai_triage"));
            SignalDeskTelemetry.WorkerItems.Add(1,
                new KeyValuePair<string, object?>("worker", "ai_triage"),
                new KeyValuePair<string, object?>("outcome", "error"));
            _logger.LogError(ex, "AI triage failed for delivery {DeliveryTag} — nacking without requeue", ea.DeliveryTag);
            // nack without requeue: message goes to DLQ if configured, otherwise dropped
            await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        }
        finally
        {
            workerStopwatch.Stop();
            SignalDeskTelemetry.WorkerDuration.Record(workerStopwatch.Elapsed.TotalMilliseconds,
                new KeyValuePair<string, object?>("worker", "ai_triage"));
        }
    }

    internal async Task ProcessMessageAsync(string messageBody, CancellationToken cancellationToken)
    {
        // Parse the outbox envelope
        var envelope = JsonSerializer.Deserialize<OutboxEnvelope>(messageBody,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (envelope is null)
            throw new InvalidOperationException("Could not deserialize outbox envelope");

        // Extract ticket data from the payload
        var payload = JsonSerializer.Deserialize<TicketCreatedPayload>(
            envelope.Payload.ToString() ?? "{}",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (payload is null || payload.TicketId == Guid.Empty)
            throw new InvalidOperationException("TicketCreated payload is missing ticketId");

        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var outboxService = scope.ServiceProvider.GetRequiredService<IOutboxService>();
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        // Serialize redeliveries of the same event across API replicas before
        // checking for a completed run or calling the external AI provider.
        var eventId = string.IsNullOrWhiteSpace(envelope.CorrelationId) ? null : envelope.CorrelationId;
        var lockKey = $"ai-triage:{envelope.OrganizationId:N}:{eventId ?? payload.TicketId.ToString("N")}";
        if (transaction is not null)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",
                cancellationToken);
        }

        // Load the ticket (bypasses global filter — we're in a background worker)
        var ticket = await db.Tickets
            .IgnoreQueryFilters()
            .Include(t => t.Customer)
            .FirstOrDefaultAsync(t => t.Id == payload.TicketId, cancellationToken);

        if (ticket is null)
        {
            _logger.LogWarning("AI triage: ticket {TicketId} not found — skipping", payload.TicketId);
            return;
        }

        // Set tenant context for the outbox write
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenantContext.SetTenant(ticket.OrganizationId);

        // RabbitMQ delivery and the transactional outbox are at-least-once.
        // Once triage has committed, a redelivered TicketCreated event must
        // not call the AI provider or emit another completion event.
        var eventAlreadyProcessed = await db.AiRuns.AnyAsync(run =>
            (eventId != null && run.EventId == eventId && run.TicketId == ticket.Id && run.RunType == "Triage") ||
            (eventId == null && run.TicketId == ticket.Id && run.RunType == "Triage" && run.Status == "Completed"),
            cancellationToken);
        if (eventAlreadyProcessed)
        {
            _logger.LogInformation(
                "AI triage: event {EventId} for ticket {TicketId} was already recorded — skipping duplicate delivery",
                eventId ?? "legacy",
                ticket.Id);
            return;
        }

        // Retrieve relevant KB articles for RAG grounding
        var searchQuery = $"{ticket.Subject} {ticket.Description}";
        IReadOnlyList<Application.Features.Knowledge.DTOs.KnowledgeArticleDto> relevantArticles;
        try
        {
            var mediator = scope.ServiceProvider.GetService<IMediator>();
            relevantArticles = mediator is null
                ? Array.Empty<Application.Features.Knowledge.DTOs.KnowledgeArticleDto>()
                : await mediator.Send(new SearchArticlesQuery(searchQuery, TopK: 3), cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            relevantArticles = Array.Empty<Application.Features.Knowledge.DTOs.KnowledgeArticleDto>();
        }

        var request = new AiTriageRequest(
            TicketId: ticket.Id,
            Subject: ticket.Subject,
            Description: ticket.Description,
            CustomerTier: ticket.Customer?.Tier ?? "Standard",
            Priority: ticket.Priority.ToString(),
            KnowledgeSources: relevantArticles.Select(a => new KnowledgeSourceContext(
                a.Id, a.Version, a.Title, a.Content[..Math.Min(a.Content.Length, 2400)])).ToArray());

        AiTriageResult? result = null;
        string status = "Completed";
        string? errorMessage = null;
        var aiStopwatch = Stopwatch.StartNew();

        // Retry AI call with exponential back-off
        for (int attempt = 1; attempt <= MaxAiRetries; attempt++)
        {
            try
            {
                result = await _aiService.AnalyzeTicketAsync(request, cancellationToken);
                break;
            }
            catch (Exception ex) when (attempt < MaxAiRetries)
            {
                _logger.LogWarning(
                    ex,
                    "AI triage attempt {Attempt}/{Max} failed for ticket {TicketId}",
                    attempt, MaxAiRetries, ticket.Id);
                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AI triage exhausted retries for ticket {TicketId}", ticket.Id);
                status = "Failed";
                errorMessage = ex.Message[..Math.Min(ex.Message.Length, 2000)];
            }
        }
        aiStopwatch.Stop();
        SignalDeskTelemetry.AiRuns.Add(1, new KeyValuePair<string, object?>("outcome", status.ToLowerInvariant()));
        SignalDeskTelemetry.AiLatency.Record(result?.LatencyMs ?? aiStopwatch.Elapsed.TotalMilliseconds);

        // Build parsed output JSON
        var parsedOutput = result is not null
            ? JsonSerializer.Serialize(new
            {
                detectedCategory = result.DetectedCategory,
                detectedSentiment = result.DetectedSentiment,
                urgencyScore = result.UrgencyScore,
                keySummaryPoints = result.KeySummaryPoints,
                suggestedResponseDraft = result.SuggestedResponseDraft,
                knowledgeSources = relevantArticles.Select(a => new { id = a.Id, version = a.Version, title = a.Title }).ToArray()
            })
            : "{}";

        var promptInputs = JsonSerializer.Serialize(new
        {
            subject = request.Subject,
            descriptionLength = request.Description.Length,
            customerTier = request.CustomerTier,
            priority = request.Priority,
            knowledgeSources = request.KnowledgeSources
        });

        var aiRun = new AiRun
        {
            OrganizationId = ticket.OrganizationId,
            TicketId = ticket.Id,
            EventId = eventId,
            RunType = "Triage",
            ModelName = result?.ModelName ?? "unknown",
            ModelVersion = result?.ModelVersion ?? "unknown",
            PromptInputsJson = promptInputs,
            RawOutputJson = result?.RawResponseJson ?? "{}",
            ParsedOutputJson = parsedOutput,
            TokenUsageTotal = result?.TokenUsageTotal ?? 0,
            LatencyMs = result?.LatencyMs ?? 0,
            Status = status,
            ErrorMessage = errorMessage
        };

        db.AiRuns.Add(aiRun);

        // Only publish AIAnalysisCompleted when analysis succeeded
        if (status == "Completed" && result is not null)
        {
            outboxService.Enqueue(
                eventType: "AIAnalysisCompleted",
                aggregateType: "Ticket",
                aggregateId: ticket.Id.ToString(),
                organizationId: ticket.OrganizationId,
                payload: new
                {
                    ticketId = ticket.Id,
                    aiRunId = aiRun.Id,
                    detectedCategory = result.DetectedCategory,
                    detectedSentiment = result.DetectedSentiment,
                    urgencyScore = result.UrgencyScore,
                    keySummaryPoints = result.KeySummaryPoints,
                    suggestedResponseDraft = result.SuggestedResponseDraft,
                    relevantArticleIds = relevantArticles.Select(a => a.Id).ToArray(),
                    latencyMs = result.LatencyMs
                });
        }

        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        _logger.LogInformation(
            "AI triage {Status} for ticket {TicketId} — run {AiRunId}, tokens: {Tokens}, latency: {Latency}ms",
            status, ticket.Id, aiRun.Id, aiRun.TokenUsageTotal, aiRun.LatencyMs);
    }

    private async Task CleanupAsync()
    {
        if (_channel is not null)
        {
            await _channel.CloseAsync();
            _channel.Dispose();
        }
        if (_connection is not null)
        {
            await _connection.CloseAsync();
            _connection.Dispose();
        }
    }

    // ---- Deserialization helpers ----

    private sealed class OutboxEnvelope
    {
        public string CorrelationId { get; set; } = string.Empty;
        public string EventType { get; set; } = string.Empty;
        public string AggregateId { get; set; } = string.Empty;
        public Guid OrganizationId { get; set; }
        public JsonElement Payload { get; set; }
    }

    private sealed class TicketCreatedPayload
    {
        public Guid TicketId { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string Priority { get; set; } = string.Empty;
        public Guid CustomerId { get; set; }
    }
}
