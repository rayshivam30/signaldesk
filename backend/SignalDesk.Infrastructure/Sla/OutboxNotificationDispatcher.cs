using System.Text.Json;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Sla;

/// <summary>Queues notifications through the transactional outbox; delivery retries are handled by its relay.</summary>
public sealed class OutboxNotificationDispatcher(IApplicationDbContext db) : INotificationDispatcher
{
    public void QueueSlaNotification(Guid organizationId, Guid ticketId, string eventType, string metric,
        DateTimeOffset deadline, string idempotencyKey)
    {
        db.OutboxMessages.Add(new OutboxMessage
        {
            OrganizationId = organizationId,
            EventType = "NotificationRequested",
            AggregateType = "Ticket",
            AggregateId = ticketId.ToString(),
            CorrelationId = idempotencyKey,
            PayloadJson = JsonSerializer.Serialize(new
            {
                notificationType = eventType,
                ticketId,
                metric,
                deadline,
                idempotencyKey
            })
        });
    }
}
