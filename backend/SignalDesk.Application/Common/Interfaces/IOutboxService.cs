namespace SignalDesk.Application.Common.Interfaces;

/// <summary>
/// Enqueues a domain event into the outbox table within the current
/// database transaction. The outbox publisher worker delivers it to
/// the message broker asynchronously.
/// </summary>
public interface IOutboxService
{
    /// <summary>
    /// Add a domain event to the outbox. The event will be persisted
    /// alongside the calling command's changes in the same transaction.
    /// </summary>
    void Enqueue(
        string eventType,
        string aggregateType,
        string aggregateId,
        Guid organizationId,
        object payload);
}
