using System.Text.Json;
using System.Diagnostics;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Infrastructure.Messaging;

/// <summary>
/// Writes domain events to the outbox table using the current
/// <see cref="ApplicationDbContext"/> without bypassing the tenant guard —
/// events are always scoped to the active tenant that raised them.
/// </summary>
public sealed class OutboxService : IOutboxService
{
    private readonly ApplicationDbContext _db;

    public OutboxService(ApplicationDbContext db)
    {
        _db = db;
    }

    public void Enqueue(
        string eventType,
        string aggregateType,
        string aggregateId,
        Guid organizationId,
        object payload)
    {
        var message = new OutboxMessage
        {
            OrganizationId = organizationId,
            EventType = eventType,
            AggregateType = aggregateType,
            AggregateId = aggregateId,
            CorrelationId = Guid.NewGuid().ToString(),
            TraceParent = Activity.Current?.Id,
            PayloadJson = JsonSerializer.Serialize(payload),
            Status = "Pending",
            RetryCount = 0
        };

        _db.OutboxMessages.Add(message);
        // Caller is responsible for SaveChangesAsync — enqueue is a unit-of-work participant
    }
}
