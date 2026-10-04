using System.Text;
using System.Text.Json;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Infrastructure.Observability;

namespace SignalDesk.Infrastructure.Messaging;

/// <summary>
/// RabbitMQ implementation of <see cref="IMessageBroker"/>.
/// Publishes to a durable topic exchange; each call opens and closes a channel
/// on the shared connection. The connection itself is kept open for the lifetime
/// of the service.
/// </summary>
public sealed class RabbitMqMessageBroker : IMessageBroker, IAsyncDisposable
{
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqMessageBroker> _logger;
    private IConnection? _connection;
    private readonly SemaphoreSlim _connectLock = new(1, 1);

    public RabbitMqMessageBroker(
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqMessageBroker> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task PublishAsync(
        string eventType,
        string aggregateType,
        string aggregateId,
        string correlationId,
        Guid organizationId,
        string payloadJson,
        CancellationToken cancellationToken = default,
        string? traceParent = null)
    {
        ActivityContext? parentContext = null;
        if (ActivityContext.TryParse(traceParent, null, out var parsedParent)) parentContext = parsedParent;
        using var activity = SignalDeskTelemetry.Activities.StartActivity(
            "rabbitmq publish", ActivityKind.Producer, parentContext ?? default);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", _options.ExchangeName);
        activity?.SetTag("messaging.message.type", eventType);
        activity?.SetTag("correlation.id", correlationId);
        var connection = await GetConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        // Declare the exchange as durable topic; idempotent — safe to call on every publish
        await channel.ExchangeDeclareAsync(
            exchange: _options.ExchangeName,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        var envelope = new
        {
            eventType,
            aggregateType,
            aggregateId,
            correlationId,
            organizationId,
            occurredAt = DateTimeOffset.UtcNow,
            payload = payloadJson
        };

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(envelope));

        var props = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = correlationId,
            Type = eventType,
            Headers = new Dictionary<string, object?>
            {
                ["organization_id"] = organizationId.ToString(),
                ["aggregate_type"] = aggregateType,
                ["correlation_id"] = correlationId,
                ["traceparent"] = Activity.Current?.Id
            }
        };

        // Routing key: "{AggregateType}.{EventType}" — e.g. "Ticket.TicketCreated"
        var routingKey = $"{aggregateType}.{eventType}";

        await channel.BasicPublishAsync(
            exchange: _options.ExchangeName,
            routingKey: routingKey,
            mandatory: false,
            basicProperties: props,
            body: body,
            cancellationToken: cancellationToken);
        SignalDeskTelemetry.OutboxMessages.Add(1, new KeyValuePair<string, object?>("outcome", "published"));

        _logger.LogDebug(
            "Published {EventType} for {AggregateType}/{AggregateId} to exchange {Exchange} with routing key {RoutingKey}",
            eventType, aggregateType, aggregateId, _options.ExchangeName, routingKey);
    }

    private async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        if (_connection is { IsOpen: true })
            return _connection;

        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is { IsOpen: true })
                return _connection;

            _logger.LogInformation("Opening RabbitMQ connection to {Host}:{Port}", _options.Host, _options.Port);

            var factory = new ConnectionFactory
            {
                HostName = _options.Host,
                Port = _options.Port,
                UserName = _options.Username,
                Password = _options.Password,
                AutomaticRecoveryEnabled = true,
                NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
            };

            _connection = await factory.CreateConnectionAsync("SignalDesk.OutboxPublisher", cancellationToken);
            return _connection;
        }
        finally
        {
            _connectLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.CloseAsync();
            _connection.Dispose();
        }
        _connectLock.Dispose();
    }
}
