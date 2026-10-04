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
}

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SIGNALDESK_TEST_POSTGRES")))
            Skip = "Set SIGNALDESK_TEST_POSTGRES to run PostgreSQL integration tests.";
    }
}
