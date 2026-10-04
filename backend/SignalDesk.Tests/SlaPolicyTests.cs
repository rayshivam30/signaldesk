using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignalDesk.Domain.Enums;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Infrastructure.Persistence;
using SignalDesk.Infrastructure.Sla;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Tests;

public sealed class SlaPolicyTests
{
    [Fact]
    public async Task OrganizationPolicyOverridesTheConfiguredDefault()
    {
        var (db, tenant, organizationId) = CreateContext();
        db.SlaPolicies.Add(new SlaPolicy
        {
            OrganizationId = organizationId,
            CustomerTier = "Enterprise",
            Priority = TicketPriority.Urgent,
            FirstResponseMinutes = 2,
            ResolutionMinutes = 20
        });
        await db.SaveChangesAsync();
        var service = new ConfiguredSlaPolicyService(db, tenant, Options.Create(new SlaPolicyOptions()));
        var createdAt = new DateTimeOffset(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

        var deadlines = await service.GetDeadlinesAsync(organizationId, TicketPriority.Urgent, "Enterprise", createdAt);

        Assert.Equal(createdAt.AddMinutes(2), deadlines.FirstResponseDeadline);
        Assert.Equal(createdAt.AddMinutes(20), deadlines.ResolutionDeadline);
    }

    [Fact]
    public async Task SavingPolicyPersistsTenantOverrideForPolicyListing()
    {
        var (db, tenant, _) = CreateContext();
        var service = new ConfiguredSlaPolicyService(db, tenant, Options.Create(new SlaPolicyOptions()));

        await service.SavePolicyAsync(new SlaPolicyDto("Premium", TicketPriority.High, 12, 90));

        var listed = await service.GetPoliciesAsync();
        var policy = Assert.Single(listed, item => item.CustomerTier == "Premium" && item.Priority == TicketPriority.High);
        Assert.Equal(12, policy.FirstResponseMinutes);
        Assert.Equal(90, policy.ResolutionMinutes);
    }

    [Fact]
    public async Task PolicyFallsBackToStandardTierAndRejectsInvalidDurations()
    {
        var (db, tenant, organizationId) = CreateContext();
        var service = new ConfiguredSlaPolicyService(db, tenant, Options.Create(new SlaPolicyOptions()));
        var createdAt = DateTimeOffset.UtcNow;

        var deadlines = await service.GetDeadlinesAsync(organizationId, TicketPriority.High, "Unknown", createdAt);

        Assert.Equal(createdAt.AddMinutes(60), deadlines.FirstResponseDeadline);
        Assert.Equal(createdAt.AddMinutes(480), deadlines.ResolutionDeadline);

        var invalidOptions = new SlaPolicyOptions
        {
            Targets = new Dictionary<string, SlaTargetOptions>
            {
                ["Standard:High"] = new(0, 30)
            }
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ConfiguredSlaPolicyService(db, tenant, Options.Create(invalidOptions))
                .GetDeadlinesAsync(organizationId, TicketPriority.High, "Standard", createdAt));
    }

    [Fact]
    public void SlaEventsAreDeduplicatedPerDeadlineAndRiskCanTransitionToBreach()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using var db = new ApplicationDbContext(options, new TenantContext());
        var ticketId = Guid.NewGuid();
        var organizationId = Guid.NewGuid();
        var deadline = DateTimeOffset.UtcNow.AddMinutes(10);
        var priorKeys = new HashSet<string>(StringComparer.Ordinal);
        var dispatcher = new RecordingNotificationDispatcher();

        SlaMonitorWorker.EvaluateMetric(db, ticketId, organizationId, "FirstResponse", deadline,
            false, deadline.AddMinutes(-5), TimeSpan.FromMinutes(15), priorKeys, dispatcher);
        SlaMonitorWorker.EvaluateMetric(db, ticketId, organizationId, "FirstResponse", deadline,
            false, deadline.AddMinutes(-4), TimeSpan.FromMinutes(15), priorKeys, dispatcher);
        SlaMonitorWorker.EvaluateMetric(db, ticketId, organizationId, "FirstResponse", deadline,
            false, deadline.AddSeconds(1), TimeSpan.FromMinutes(15), priorKeys, dispatcher);

        Assert.Equal(2, db.TicketEvents.Local.Count);
        Assert.Contains(db.TicketEvents.Local, ticketEvent => ticketEvent.EventType == "SLARiskDetected");
        Assert.Contains(db.TicketEvents.Local, ticketEvent => ticketEvent.EventType == "SLABreached");
        Assert.Equal(2, db.OutboxMessages.Local.Count);
        Assert.Equal(2, dispatcher.Count);
    }

    [Fact]
    public void NotificationDispatcherWritesPersistentInboxAndOutboxRequest()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using var db = new ApplicationDbContext(options, new TenantContext());
        var dispatcher = new OutboxNotificationDispatcher(db);
        var organizationId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();

        dispatcher.QueueSlaNotification(organizationId, ticketId, "SLABreached", "Resolution",
            DateTimeOffset.UtcNow, "SLABreached:Resolution:123");

        var notification = Assert.Single(db.Notifications.Local);
        Assert.Equal(ticketId, notification.TicketId);
        Assert.Equal("SLABreached", notification.EventType);
        Assert.Single(db.OutboxMessages.Local);
    }

    private sealed class RecordingNotificationDispatcher : INotificationDispatcher
    {
        public int Count { get; private set; }
        public void QueueSlaNotification(Guid organizationId, Guid ticketId, string eventType, string metric,
            DateTimeOffset deadline, string idempotencyKey) => Count++;
    }

    private static (ApplicationDbContext Db, TenantContext Tenant, Guid OrganizationId) CreateContext()
    {
        var organizationId = Guid.NewGuid();
        var tenant = new TenantContext();
        tenant.SetTenant(organizationId);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        return (new ApplicationDbContext(options, tenant), tenant, organizationId);
    }
}
