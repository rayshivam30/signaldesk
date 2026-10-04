using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Infrastructure.Sla;

public sealed class AutoCloseWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<AutoCloseOptions> options,
    ILogger<AutoCloseWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Clamp(options.Value.PollIntervalMinutes, 1, 60));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await CloseIdleTicketsAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Auto-close pass failed"); }
            await Task.Delay(interval, stoppingToken);
        }
    }

    internal async Task CloseIdleTicketsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var cutoff = DateTimeOffset.UtcNow.AddHours(-Math.Clamp(options.Value.IdleHours, 1, 24 * 365));
        var candidates = await db.Tickets.IgnoreQueryFilters()
            .Where(t => t.Status == TicketStatus.Resolved && t.ResolvedAt != null && t.ResolvedAt <= cutoff)
            .OrderBy(t => t.ResolvedAt).Take(200).ToListAsync(cancellationToken);
        foreach (var ticket in candidates)
        {
            ticket.Status = TicketStatus.Closed;
            ticket.UpdatedAt = DateTimeOffset.UtcNow;
            db.TicketEvents.Add(new TicketEvent
            {
                OrganizationId = ticket.OrganizationId,
                TicketId = ticket.Id,
                EventType = "TicketAutoClosed",
                PayloadJson = "{\"from\":\"Resolved\",\"to\":\"Closed\"}"
            });
        }
        if (candidates.Count > 0)
        {
            await db.SaveSlaChangesAsync(cancellationToken);
            logger.LogInformation("Auto-closed {Count} resolved tickets", candidates.Count);
        }
    }
}
