using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using SignalDesk.Infrastructure.Messaging;

namespace SignalDesk.Tests;

public sealed class RabbitMqEventContractIntegrationTests
{
    [RabbitMqFact]
    public async Task BrokerPublishesRoutedEnvelopeAndMetadataHeaders()
    {
        var options = ReadOptions();
        var exchange = $"signaldesk.contract.{Guid.NewGuid():N}";
        var queue = $"signaldesk.contract.{Guid.NewGuid():N}";
        var factory = new ConnectionFactory
        {
            HostName = options.Host,
            Port = options.Port,
            UserName = options.Username,
            Password = options.Password
        };

        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, autoDelete: false);
        await channel.QueueDeclareAsync(queue, durable: false, exclusive: true, autoDelete: true);
        await channel.QueueBindAsync(queue, exchange, "Ticket.TicketCreated");

        try
        {
            var publisherOptions = Options.Create(new RabbitMqOptions
            {
                Host = options.Host,
                Port = options.Port,
                Username = options.Username,
                Password = options.Password,
                ExchangeName = exchange
            });
            await using var broker = new RabbitMqMessageBroker(
                publisherOptions,
                NullLogger<RabbitMqMessageBroker>.Instance);

            var organizationId = Guid.NewGuid();
            await broker.PublishAsync(
                "TicketCreated",
                "Ticket",
                "ticket-42",
                "correlation-42",
                organizationId,
                "{\"ticketId\":\"ticket-42\"}");

            var delivery = await channel.BasicGetAsync(queue, autoAck: false);
            Assert.NotNull(delivery);

            using var envelope = JsonDocument.Parse(Encoding.UTF8.GetString(delivery.Body.Span));
            var root = envelope.RootElement;
            Assert.Equal("TicketCreated", root.GetProperty("eventType").GetString());
            Assert.Equal("Ticket", root.GetProperty("aggregateType").GetString());
            Assert.Equal("ticket-42", root.GetProperty("aggregateId").GetString());
            Assert.Equal("correlation-42", root.GetProperty("correlationId").GetString());
            Assert.Equal(organizationId, root.GetProperty("organizationId").GetGuid());
            Assert.Equal("{\"ticketId\":\"ticket-42\"}", root.GetProperty("payload").GetString());
            Assert.Equal("application/json", delivery.BasicProperties.ContentType);
            Assert.Equal("TicketCreated", delivery.BasicProperties.Type);
            Assert.Equal("correlation-42", delivery.BasicProperties.MessageId);
            Assert.Equal(organizationId.ToString(), Encoding.UTF8.GetString((byte[])delivery.BasicProperties.Headers!["organization_id"]!));
            Assert.Equal("Ticket", Encoding.UTF8.GetString((byte[])delivery.BasicProperties.Headers["aggregate_type"]!));
            Assert.Equal("correlation-42", Encoding.UTF8.GetString((byte[])delivery.BasicProperties.Headers["correlation_id"]!));

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
        }
        finally
        {
            await channel.QueueDeleteAsync(queue);
            await channel.ExchangeDeleteAsync(exchange, ifUnused: false);
        }
    }

    private static RabbitMqOptions ReadOptions() => new()
    {
        Host = Environment.GetEnvironmentVariable("SIGNALDESK_TEST_RABBITMQ_HOST")!,
        Port = int.TryParse(Environment.GetEnvironmentVariable("SIGNALDESK_TEST_RABBITMQ_PORT"), out var port) ? port : 5672,
        Username = Environment.GetEnvironmentVariable("SIGNALDESK_TEST_RABBITMQ_USERNAME") ?? "signaldesk_test",
        Password = Environment.GetEnvironmentVariable("SIGNALDESK_TEST_RABBITMQ_PASSWORD") ?? "signaldesk_test"
    };
}

public sealed class RabbitMqFactAttribute : FactAttribute
{
    public RabbitMqFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SIGNALDESK_TEST_RABBITMQ_HOST")))
            Skip = "Set SIGNALDESK_TEST_RABBITMQ_HOST to run RabbitMQ integration tests.";
    }
}
