namespace SignalDesk.Application.Common.Interfaces;

/// <summary>
/// Abstraction for publishing domain events to the message broker.
/// Implementations should be idempotent: publishing the same message ID twice
/// must not produce duplicate consumer side-effects (consumers enforce idempotency).
/// </summary>
public interface IMessageBroker
{
    /// <summary>
    /// Publish a serialized domain event to the broker exchange.
    /// </summary>
    /// <param name="eventType">Routing key / event name (e.g. "TicketCreated").</param>
    /// <param name="aggregateType">Source aggregate type (e.g. "Ticket").</param>
    /// <param name="aggregateId">Source aggregate ID.</param>
    /// <param name="correlationId">Correlation ID for distributed tracing.</param>
    /// <param name="organizationId">Tenant owning this event.</param>
    /// <param name="payloadJson">Pre-serialized JSON payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task PublishAsync(
        string eventType,
        string aggregateType,
        string aggregateId,
        string correlationId,
        Guid organizationId,
        string payloadJson,
        CancellationToken cancellationToken = default,
        string? traceParent = null);
}
