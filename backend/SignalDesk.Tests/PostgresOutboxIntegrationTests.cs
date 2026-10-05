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
    public async Task ConcurrentOutboxLeases_ClaimDistinctRowsWithoutHoldingLocks()
    {
        var connectionString = Environment.GetEnvironmentVariable("SIGNALDESK_TEST_POSTGRES")!;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionString, postgres =>
                postgres.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName))
            .Options;
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var organization = new Organization { Name = "Concurrent claim test", Slug = $"claim-{Guid.NewGuid():N}" };

        var tenantContext = new TenantContext();
        await using (var seedDb = new ApplicationDbContext(options, tenantContext))
        {
            await seedDb.Database.MigrateAsync();
            seedDb.Organizations.Add(organization);
            await seedDb.SaveChangesAsync();
            tenantContext.SetTenant(organization.Id);
            seedDb.OutboxMessages.AddRange(
                CreatePendingMessage(firstId, organization.Id, now),
                CreatePendingMessage(secondId, organization.Id, now.AddSeconds(1)));
            await seedDb.SaveChangesAsync();
        }

        try
        {
            await using var firstWorkerDb = new ApplicationDbContext(options, new TenantContext());
            await using var secondWorkerDb = new ApplicationDbContext(options, new TenantContext());

            var firstToken = Guid.NewGuid();
            var secondToken = Guid.NewGuid();
            var firstClaim = await OutboxLeaseService.ClaimPendingBatchAsync(
                firstWorkerDb, firstToken, 1, 3, emailEvents: false, CancellationToken.None, eventType: "LeaseIntegrationTest");
            var secondClaim = await OutboxLeaseService.ClaimPendingBatchAsync(
                secondWorkerDb, secondToken, 1, 3, emailEvents: false, CancellationToken.None, eventType: "LeaseIntegrationTest");

            Assert.Equal(firstId, Assert.Single(firstClaim).Id);
            Assert.Equal(secondId, Assert.Single(secondClaim).Id);
            Assert.Equal(firstToken, firstClaim[0].ClaimToken);
            Assert.Equal(secondToken, secondClaim[0].ClaimToken);
            Assert.NotNull(firstClaim[0].LeaseExpiresAt);
        }
        finally
        {
            await using var cleanupDb = new ApplicationDbContext(options, new TenantContext());
            await cleanupDb.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM outbox_messages WHERE \"Id\" IN ({firstId}, {secondId})");
            await cleanupDb.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM organizations WHERE \"Id\" = {organization.Id}");
        }
    }

    private static OutboxMessage CreatePendingMessage(Guid id, Guid organizationId, DateTimeOffset createdAt) => new()
    {
        Id = id,
        OrganizationId = organizationId,
        EventType = "LeaseIntegrationTest",
        AggregateType = "Ticket",
        AggregateId = Guid.NewGuid().ToString(),
        CorrelationId = Guid.NewGuid().ToString(),
        PayloadJson = "{}",
        Status = "Pending",
        CreatedAt = createdAt
    };

}

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SIGNALDESK_TEST_POSTGRES")))
            Skip = "Set SIGNALDESK_TEST_POSTGRES to run PostgreSQL integration tests.";
    }
}
