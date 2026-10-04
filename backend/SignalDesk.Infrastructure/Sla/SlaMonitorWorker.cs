using System.Text.Json;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure.Persistence;
using SignalDesk.Infrastructure.Observability;

namespace SignalDesk.Infrastructure.Sla;

public sealed class SlaMonitorWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SlaMonitorWorker> _logger;
    private readonly SlaMonitorOptions _options;

    public SlaMonitorWorker(IServiceScopeFactory scopeFactory, ILogger<SlaMonitorWorker> logger,
        IOptions<SlaMonitorOptions> options)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await EvaluateAsync(DateTimeOffset.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                SignalDeskTelemetry.WorkerErrors.Add(1, new KeyValuePair<string, object?>("worker", "sla_monitor"));
                _logger.LogError(exception, "SLA evaluation failed; will retry on the next poll.");
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(5, _options.PollingIntervalSeconds)), stoppingToken);
        }
    }

    internal async Task EvaluateAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var activity = SignalDeskTelemetry.Activities.StartActivity("sla evaluate", ActivityKind.Internal);
        var stopwatch = Stopwatch.StartNew();
        activity?.SetTag("worker.name", "sla_monitor");
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();
        var tickets = await db.Tickets.IgnoreQueryFilters()
            .Where(ticket => ticket.Status != TicketStatus.Resolved && ticket.Status != TicketStatus.Closed &&
                (ticket.FirstResponseDeadline != null || ticket.ResolutionDeadline != null))
            .Select(ticket => new
            {
                ticket.Id, ticket.OrganizationId, ticket.FirstResponseDeadline, ticket.ResolutionDeadline,
                ticket.FirstRespondedAt, ticket.Status, ticket.ResolutionSlaPausedAt
            })
            .ToListAsync(cancellationToken);
        if (tickets.Count == 0)
        {
            SignalDeskTelemetry.WorkerDuration.Record(stopwatch.Elapsed.TotalMilliseconds,
                new KeyValuePair<string, object?>("worker", "sla_monitor"));
            return;
        }

        var ticketIds = tickets.Select(ticket => ticket.Id).ToArray();
        var priorEventRows = await db.TicketEvents.IgnoreQueryFilters()
            .Where(ticketEvent => ticketIds.Contains(ticketEvent.TicketId) && ticketEvent.IdempotencyKey != null)
            .Select(ticketEvent => new { ticketEvent.TicketId, ticketEvent.IdempotencyKey })
            .ToListAsync(cancellationToken);
        var priorKeys = priorEventRows
            .Select(ticketEvent => $"{ticketEvent.TicketId:N}:{ticketEvent.IdempotencyKey}")
            .ToHashSet(StringComparer.Ordinal);
        var riskWindow = TimeSpan.FromMinutes(Math.Max(1, _options.RiskWindowMinutes));

        foreach (var ticket in tickets)
        {
            EvaluateMetric(db, ticket.Id, ticket.OrganizationId, "FirstResponse", ticket.FirstResponseDeadline,
                ticket.FirstRespondedAt is not null, now, riskWindow, priorKeys, notifications);
            EvaluateMetric(db, ticket.Id, ticket.OrganizationId, "Resolution", ticket.ResolutionDeadline,
                ticket.Status is TicketStatus.Resolved or TicketStatus.Closed || ticket.ResolutionSlaPausedAt.HasValue,
                now, riskWindow, priorKeys, notifications);
        }

        try
        {
            await db.SaveSlaChangesAsync(cancellationToken);
            var publisher = scope.ServiceProvider.GetService<ITicketRealtimePublisher>();
            if (publisher is not null)
            {
                foreach (var ticketEvent in db.ChangeTracker.Entries<TicketEvent>()
                             .Where(entry => entry.State == EntityState.Unchanged && entry.Entity.IdempotencyKey != null)
                             .Select(entry => entry.Entity))
                    await publisher.PublishChangedAsync(ticketEvent.OrganizationId, ticketEvent.TicketId,
                        ticketEvent.EventType, cancellationToken);
            }
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another application instance may have claimed the same idempotency key first.
            _logger.LogInformation(exception, "An SLA event was concurrently recorded; duplicate was discarded.");
            db.ChangeTracker.Clear();
        }
        SignalDeskTelemetry.WorkerItems.Add(tickets.Count,
            new KeyValuePair<string, object?>("worker", "sla_monitor"),
            new KeyValuePair<string, object?>("outcome", "evaluated"));
        SignalDeskTelemetry.WorkerDuration.Record(stopwatch.Elapsed.TotalMilliseconds,
            new KeyValuePair<string, object?>("worker", "sla_monitor"));
    }

    internal static void EvaluateMetric(ApplicationDbContext db, Guid ticketId, Guid organizationId,
        string metric, DateTimeOffset? deadline, bool complete, DateTimeOffset now, TimeSpan riskWindow,
        HashSet<string> priorKeys, INotificationDispatcher notifications)
    {
        if (complete || deadline is null) return;
        var breached = now >= deadline.Value;
        var atRisk = !breached && now >= deadline.Value - riskWindow;
        if (!breached && !atRisk) return;

        var eventType = breached ? "SLABreached" : "SLARiskDetected";
        var key = $"{eventType}:{metric}:{deadline.Value.UtcTicks}";
        if (!priorKeys.Add($"{ticketId:N}:{key}")) return;

        db.TicketEvents.Add(new TicketEvent
        {
            OrganizationId = organizationId,
            TicketId = ticketId,
            EventType = eventType,
            IdempotencyKey = key,
            PayloadJson = JsonSerializer.Serialize(new { ticketId, metric, deadline = deadline.Value, detectedAt = now })
        });
        db.OutboxMessages.Add(new OutboxMessage
        {
            OrganizationId = organizationId,
            EventType = eventType,
            AggregateType = "Ticket",
            AggregateId = ticketId.ToString(),
            CorrelationId = Guid.NewGuid().ToString("N"),
            TraceParent = Activity.Current?.Id,
            PayloadJson = JsonSerializer.Serialize(new { ticketId, metric, deadline = deadline.Value, detectedAt = now })
        });
        notifications.QueueSlaNotification(organizationId, ticketId, eventType, metric, deadline.Value, key);
    }
}
