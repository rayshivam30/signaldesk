namespace SignalDesk.Application.Common.Interfaces;

public interface INotificationDispatcher
{
    void QueueSlaNotification(Guid organizationId, Guid ticketId, string eventType, string metric,
        DateTimeOffset deadline, string idempotencyKey);
}
