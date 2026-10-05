using Microsoft.EntityFrameworkCore;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence;

internal static class OutboxLeaseService
{
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);

    public static async Task<List<OutboxMessage>> ClaimPendingBatchAsync(
        ApplicationDbContext db,
        Guid claimToken,
        int batchSize,
        int maxRetries,
        bool emailEvents,
        CancellationToken cancellationToken,
        string? eventType = null)
    {
        var now = DateTimeOffset.UtcNow;
        var pending = db.OutboxMessages.IgnoreQueryFilters()
            .Where(message => message.Status == "Pending" && message.RetryCount < maxRetries &&
                              (message.LeaseExpiresAt == null || message.LeaseExpiresAt <= now) &&
                              (emailEvents
                                  ? message.EventType == "TicketReplyEmailRequested" || message.EventType == "AccountEmailRequested"
                                  : message.EventType != "TicketReplyEmailRequested" && message.EventType != "AccountEmailRequested") &&
                              (eventType == null || message.EventType == eventType));

        if (!db.Database.IsRelational())
        {
            var inMemoryBatch = await pending.OrderBy(message => message.CreatedAt)
                .Take(batchSize).ToListAsync(cancellationToken);
            foreach (var message in inMemoryBatch)
            {
                message.ClaimToken = claimToken;
                message.LeaseExpiresAt = now.Add(LeaseDuration);
            }
            return inMemoryBatch;
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            var eventTypeFilter = eventType ?? string.Empty;
            var lockedIds = await db.Database.SqlQuery<Guid>($"""
                SELECT "Id" AS "Value" FROM outbox_messages
                WHERE "Status" = 'Pending'
                  AND "RetryCount" < {maxRetries}
                  AND ({eventTypeFilter} = '' OR "EventType" = {eventTypeFilter})
                  AND ("LeaseExpiresAt" IS NULL OR "LeaseExpiresAt" <= {now})
                  AND (({emailEvents} AND "EventType" IN ('TicketReplyEmailRequested', 'AccountEmailRequested'))
                       OR (NOT {emailEvents} AND "EventType" NOT IN ('TicketReplyEmailRequested', 'AccountEmailRequested')))
                ORDER BY "CreatedAt"
                LIMIT {Math.Max(batchSize, 1)}
                FOR UPDATE SKIP LOCKED
                """).ToListAsync(cancellationToken);

            if (lockedIds.Count > 0)
            {
                var leaseExpiresAt = now.Add(LeaseDuration);
                await db.OutboxMessages.IgnoreQueryFilters()
                    .Where(message => lockedIds.Contains(message.Id) && message.Status == "Pending")
                    .ExecuteUpdateAsync(update => update
                        .SetProperty(message => message.ClaimToken, claimToken)
                        .SetProperty(message => message.LeaseExpiresAt, leaseExpiresAt), cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        // The claim transaction is deliberately committed before callers make
        // broker or SMTP requests. External I/O must not hold row locks open.
        return await db.OutboxMessages.IgnoreQueryFilters()
            .Where(message => message.ClaimToken == claimToken)
            .OrderBy(message => message.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public static async Task<bool> CompleteClaimAsync(
        ApplicationDbContext db,
        OutboxMessage message,
        Guid claimToken,
        CancellationToken cancellationToken)
    {
        if (!db.Database.IsRelational())
        {
            message.ClaimToken = null;
            message.LeaseExpiresAt = null;
            await db.SaveOutboxChangesAsync(cancellationToken);
            return true;
        }

        var affected = await db.OutboxMessages.IgnoreQueryFilters()
            .Where(candidate => candidate.Id == message.Id && candidate.ClaimToken == claimToken)
            .ExecuteUpdateAsync(update => update
                .SetProperty(candidate => candidate.Status, message.Status)
                .SetProperty(candidate => candidate.RetryCount, message.RetryCount)
                .SetProperty(candidate => candidate.ProcessedAt, message.ProcessedAt)
                .SetProperty(candidate => candidate.ErrorMessage, message.ErrorMessage)
                .SetProperty(candidate => candidate.ClaimToken, (Guid?)null)
                .SetProperty(candidate => candidate.LeaseExpiresAt, (DateTimeOffset?)null), cancellationToken);

        db.Entry(message).State = EntityState.Detached;
        return affected == 1;
    }
}
