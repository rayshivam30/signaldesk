using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignalDesk.Domain.Enums;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Infrastructure.Persistence;
using SignalDesk.Infrastructure.Sla;

namespace SignalDesk.Tests;

public sealed class SlaPolicyTests
{
    [Fact]
    public void ConfiguredPolicyUsesTierAndPriorityAndServerSuppliedCreationTime()
    {
        var service = new ConfiguredSlaPolicyService(Options.Create(new SlaPolicyOptions()));
        var createdAt = new DateTimeOffset(2026, 10, 4, 12, 0, 0, TimeSpan.Zero);

        var deadlines = service.GetDeadlines(TicketPriority.Urgent, "Enterprise", createdAt);

        Assert.Equal(createdAt.AddMinutes(5), deadlines.FirstResponseDeadline);
        Assert.Equal(createdAt.AddMinutes(60), deadlines.ResolutionDeadline);
    }

    [Fact]
    public void PolicyFallsBackToStandardTierAndRejectsInvalidDurations()
    {
        var service = new ConfiguredSlaPolicyService(Options.Create(new SlaPolicyOptions()));
        var createdAt = DateTimeOffset.UtcNow;

        var deadlines = service.GetDeadlines(TicketPriority.High, "Unknown", createdAt);

        Assert.Equal(createdAt.AddMinutes(60), deadlines.FirstResponseDeadline);
        Assert.Equal(createdAt.AddMinutes(480), deadlines.ResolutionDeadline);

        var invalidOptions = new SlaPolicyOptions
        {
            Targets = new Dictionary<string, SlaTargetOptions>
            {
                ["Standard:High"] = new(0, 30)
            }
        };
        Assert.Throws<InvalidOperationException>(() =>
            new ConfiguredSlaPolicyService(Options.Create(invalidOptions))
                .GetDeadlines(TicketPriority.High, "Standard", createdAt));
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

    private sealed class RecordingNotificationDispatcher : INotificationDispatcher
    {
        public int Count { get; private set; }
        public void QueueSlaNotification(Guid organizationId, Guid ticketId, string eventType, string metric,
            DateTimeOffset deadline, string idempotencyKey) => Count++;
    }
}
