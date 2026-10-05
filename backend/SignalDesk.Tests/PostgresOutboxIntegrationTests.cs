using Microsoft.EntityFrameworkCore;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Tests;

public sealed class PostgresOutboxIntegrationTests
{
    [PostgresFact]
    public async Task MigrationsAndTenantOutbox_RoundTripAgainstPostgres()
    {
        var connectionString = Environment.GetEnvironmentVariable("SIGNALDESK_TEST_POSTGRES")!;
        var tenantContext = new TenantContext();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionString, postgres =>
                postgres.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName))
            .Options;

        await using var db = new ApplicationDbContext(options, tenantContext);
        await db.Database.MigrateAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();

        var organization = new Organization { Name = "Integration test", Slug = $"integration-{Guid.NewGuid():N}" };
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();
        tenantContext.SetTenant(organization.Id);

        var message = new OutboxMessage
        {
            OrganizationId = organization.Id,
            EventType = "TicketCreated",
            AggregateType = "Ticket",
            AggregateId = Guid.NewGuid().ToString(),
            CorrelationId = Guid.NewGuid().ToString(),
            PayloadJson = "{\"subject\":\"Postgres integration\"}",
            Status = "Pending"
        };
        db.OutboxMessages.Add(message);
        await db.SaveChangesAsync();

        var persisted = await db.OutboxMessages.SingleAsync(row => row.Id == message.Id);

        Assert.Equal(organization.Id, persisted.OrganizationId);
        Assert.Equal("TicketCreated", persisted.EventType);
        Assert.Equal(message.PayloadJson, persisted.PayloadJson);

        await transaction.RollbackAsync();
    }

    [PostgresFact]
    public async Task ConcurrentOutboxClaims_SkipRowsLockedByAnotherWorker()
    {
        var connectionString = Environment.GetEnvironmentVariable("SIGNALDESK_TEST_POSTGRES")!;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionString, postgres =>
                postgres.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName))
            .Options;
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var seedDb = new ApplicationDbContext(options, new TenantContext()))
        {
            await seedDb.Database.MigrateAsync();
            seedDb.OutboxMessages.AddRange(
                CreatePendingMessage(firstId, now),
                CreatePendingMessage(secondId, now.AddSeconds(1)));
            await seedDb.SaveChangesAsync();
        }

        try
        {
            await using var firstWorkerDb = new ApplicationDbContext(options, new TenantContext());
            await using var secondWorkerDb = new ApplicationDbContext(options, new TenantContext());
            await using var firstTransaction = await firstWorkerDb.Database.BeginTransactionAsync();
            await using var secondTransaction = await secondWorkerDb.Database.BeginTransactionAsync();

            var firstClaim = await ClaimNextOutboxRowAsync(firstWorkerDb);
            var secondClaim = await ClaimNextOutboxRowAsync(secondWorkerDb);

            Assert.Equal(firstId, Assert.Single(firstClaim));
            Assert.Equal(secondId, Assert.Single(secondClaim));

            await firstTransaction.RollbackAsync();
            await secondTransaction.RollbackAsync();
        }
        finally
        {
            await using var cleanupDb = new ApplicationDbContext(options, new TenantContext());
            await cleanupDb.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM outbox_messages WHERE \"Id\" IN ({firstId}, {secondId})");
        }
    }

    private static OutboxMessage CreatePendingMessage(Guid id, DateTimeOffset createdAt) => new()
    {
        Id = id,
        OrganizationId = Guid.NewGuid(),
        EventType = "TicketCreated",
        AggregateType = "Ticket",
        AggregateId = Guid.NewGuid().ToString(),
        CorrelationId = Guid.NewGuid().ToString(),
        PayloadJson = "{}",
        Status = "Pending",
        CreatedAt = createdAt
    };

    private static Task<List<Guid>> ClaimNextOutboxRowAsync(ApplicationDbContext db) =>
        db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM outbox_messages
            WHERE "Status" = 'Pending'
            ORDER BY "CreatedAt"
            LIMIT 1
            FOR UPDATE SKIP LOCKED
            """).ToListAsync();
}

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SIGNALDESK_TEST_POSTGRES")))
            Skip = "Set SIGNALDESK_TEST_POSTGRES to run PostgreSQL integration tests.";
    }
}
