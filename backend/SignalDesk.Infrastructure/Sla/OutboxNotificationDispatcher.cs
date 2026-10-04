using System.Text.Json;
using System.Diagnostics;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Sla;

/// <summary>Queues notifications through the transactional outbox; delivery retries are handled by its relay.</summary>
public sealed class OutboxNotificationDispatcher(IApplicationDbContext db) : INotificationDispatcher
{
    public void QueueSlaNotification(Guid organizationId, Guid ticketId, string eventType, string metric,
        DateTimeOffset deadline, string idempotencyKey)
    {
        var isBreach = eventType == "SLABreached";
        db.Notifications.Add(new UserNotification
        {
            OrganizationId = organizationId,
            TicketId = ticketId,
            EventType = eventType,
            Title = isBreach ? $"{metric} SLA breached" : $"{metric} SLA at risk",
            Message = isBreach
                ? $"The {metric} target was due at {deadline:u}."
                : $"The {metric} target is due at {deadline:u}.",
            IdempotencyKey = idempotencyKey
        });
        db.OutboxMessages.Add(new OutboxMessage
        {
            OrganizationId = organizationId,
            EventType = "NotificationRequested",
            AggregateType = "Ticket",
            AggregateId = ticketId.ToString(),
            CorrelationId = idempotencyKey,
            TraceParent = Activity.Current?.Id,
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
