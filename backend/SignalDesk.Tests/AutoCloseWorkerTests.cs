using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure.Persistence;
using SignalDesk.Infrastructure.Sla;

namespace SignalDesk.Tests;

public class AutoCloseWorkerTests
{
    [Fact]
    public async Task CloseIdleTickets_ClosesOnlyResolvedTicketsPastConfiguredWindow()
    {
        var orgId = Guid.NewGuid();
        var tenant = new TenantContext();
        tenant.SetTenant(orgId);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options, tenant);
        var old = new Ticket { OrganizationId = orgId, Subject = "Old", Status = TicketStatus.Resolved, ResolvedAt = DateTimeOffset.UtcNow.AddDays(-3) };
        var recent = new Ticket { OrganizationId = orgId, Subject = "Recent", Status = TicketStatus.Resolved, ResolvedAt = DateTimeOffset.UtcNow.AddHours(-1) };
        var open = new Ticket { OrganizationId = orgId, Subject = "Open", Status = TicketStatus.Open, ResolvedAt = DateTimeOffset.UtcNow.AddDays(-3) };
        db.Tickets.AddRange(old, recent, open);
        await db.SaveChangesAsync();

        using var provider = new ServiceCollection().AddSingleton(db).BuildServiceProvider();
        var worker = new AutoCloseWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AutoCloseOptions { IdleHours = 48 }), NullLogger<AutoCloseWorker>.Instance);
        await worker.CloseIdleTicketsAsync(CancellationToken.None);

        Assert.Equal(TicketStatus.Closed, (await db.Tickets.IgnoreQueryFilters().SingleAsync(t => t.Id == old.Id)).Status);
        Assert.Equal(TicketStatus.Resolved, (await db.Tickets.IgnoreQueryFilters().SingleAsync(t => t.Id == recent.Id)).Status);
        Assert.Single(await db.TicketEvents.IgnoreQueryFilters().Where(e => e.TicketId == old.Id && e.EventType == "TicketAutoClosed").ToListAsync());
    }
}
