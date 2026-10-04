namespace SignalDesk.Infrastructure.Messaging;

/// <summary>
/// Configuration options for the RabbitMQ message broker connection.
/// Bind from the "RabbitMQ" configuration section.
/// </summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMQ";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string Username { get; set; } = "guest";
    public string Password { get; set; } = "guest";

    /// <summary>
    /// The topic exchange SignalDesk publishes all domain events to.
    /// Consumers bind queues with routing key patterns (e.g. "Ticket.*").
    /// </summary>
    public string ExchangeName { get; set; } = "signaldesk.events";
}
