using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Api.Endpoints;

public static class AnalyticsEndpoints
{
    public static void MapAnalyticsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/analytics/overview", async (
            DateOnly? from,
            DateOnly? to,
            ApplicationDbContext db,
            ITenantContext tenant,
            CancellationToken ct) =>
        {
            if (!tenant.OrganizationId.HasValue) return Results.Unauthorized();
            var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var start = from ?? end.AddDays(-29);
            if (start > end || end.DayNumber - start.DayNumber > 364)
                return Results.BadRequest(new { title = "Choose a date range of 365 days or less." });

            var beginUtc = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            var endUtc = new DateTimeOffset(end.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            var range = db.Tickets.AsNoTracking().Where(ticket => ticket.CreatedAt >= beginUtc && ticket.CreatedAt < endUtc);
            var total = await range.CountAsync(ct);
            var byStatus = await range.GroupBy(ticket => ticket.Status)
                .Select(group => new { status = group.Key.ToString(), count = group.Count() }).ToListAsync(ct);
            var daily = await range.GroupBy(ticket => ticket.CreatedAt.Date)
                .Select(group => new { date = group.Key, count = group.Count() })
                .OrderBy(item => item.date).ToListAsync(ct);
            var resolved = await range.Where(ticket => ticket.ResolvedAt != null && ticket.ResolutionDeadline != null)
                .Select(ticket => new { ticket.ResolvedAt, ticket.ResolutionDeadline }).ToListAsync(ct);
            var slaHitRate = resolved.Count == 0 ? (double?)null
                : (double)resolved.Count(item => item.ResolvedAt <= item.ResolutionDeadline) / resolved.Count;
            var responseTimes = await range.Where(ticket => ticket.FirstRespondedAt >= ticket.CreatedAt)
                .Select(ticket => new { ticket.CreatedAt, ticket.FirstRespondedAt }).ToListAsync(ct);
            var averageFirstResponseMinutes = responseTimes.Count == 0 ? (double?)null
                : responseTimes.Average(item => (item.FirstRespondedAt!.Value - item.CreatedAt).TotalMinutes);
            var agentLoad = await range.Where(ticket => ticket.AssignedAgentId != null)
                .GroupBy(ticket => new { ticket.AssignedAgentId, Name = ticket.AssignedAgent!.FullName })
                .Select(group => new { agentId = group.Key.AssignedAgentId, agentName = group.Key.Name, count = group.Count() })
                .OrderByDescending(item => item.count).Take(10).ToListAsync(ct);

            return Results.Ok(new
            {
                from = start,
                to = end,
                totalTickets = total,
                byStatus,
                dailyVolume = Enumerable.Range(0, end.DayNumber - start.DayNumber + 1).Select(i => new
                {
                    date = start.AddDays(i),
                    count = daily.FirstOrDefault(d => DateOnly.FromDateTime(d.date) == start.AddDays(i))?.count ?? 0
                }),
                slaHitRate,
                resolvedWithSlaCount = resolved.Count,
                averageFirstResponseMinutes,
                agentLoad
            });
        })
        .WithTags("Analytics")
        .WithSummary("Get organization-scoped ticket volume, SLA, and agent workload metrics")
        .RequireAuthorization("SupportStaff");
    }
}
