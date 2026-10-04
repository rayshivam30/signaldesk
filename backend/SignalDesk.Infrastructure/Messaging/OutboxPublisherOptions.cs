namespace SignalDesk.Infrastructure.Messaging;

/// <summary>
/// Configuration for the outbox publisher background service.
/// Bind from the "OutboxPublisher" configuration section.
/// </summary>
public sealed class OutboxPublisherOptions
{
    public const string SectionName = "OutboxPublisher";

    /// <summary>
    /// How many seconds to wait between polling cycles.
    /// </summary>
    public int PollingIntervalSeconds { get; set; } = 5;

    /// <summary>
    /// Maximum number of messages to process per polling cycle.
    /// </summary>
    public int BatchSize { get; set; } = 50;
}
