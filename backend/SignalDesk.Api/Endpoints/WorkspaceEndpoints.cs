using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Api.Endpoints;

public static class WorkspaceEndpoints
{
    public record AccessChange(UserRole Role, bool Active);
    public record Retention(int Days);
    public record Feedback(string Verdict);

    public static void MapWorkspaceEndpoints(this IEndpointRouteBuilder app)
    {
        var staff = app.MapGroup("/api/v1").RequireAuthorization("SupportStaff");
        staff.MapGet("/tickets/{id:guid}/activity", async (Guid id, IApplicationDbContext db, CancellationToken ct) =>
            await db.TicketEvents.AsNoTracking().Where(e => e.TicketId == id)
                .OrderByDescending(e => e.CreatedAt).Take(100)
                .Select(e => new { e.Id, e.CreatedAt, e.EventType, e.PayloadJson }).ToListAsync(ct));

        staff.MapPost("/tickets/{id:guid}/ai-runs/{run:guid}/feedback", async (Guid id, Guid run, Feedback input,
            HttpContext context, IApplicationDbContext db, CancellationToken ct) =>
        {
            if (input.Verdict is not ("Useful" or "Incorrect" or "Inserted" or "Edited" or "Sent")) return Results.BadRequest();
            var result = await db.AiRuns.SingleOrDefaultAsync(a => a.Id == run && a.TicketId == id, ct);
            if (result == null) return Results.NotFound();
            var actor = Guid.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var key = $"feedback:{run:N}:{actor:N}:{(input.Verdict is "Useful" or "Incorrect" ? "vote" : input.Verdict)}";
            if (await db.TicketEvents.AnyAsync(e => e.TicketId == id && e.IdempotencyKey == key, ct)) return Results.NoContent();
            db.TicketEvents.Add(new TicketEvent
            {
                ActorId = actor, TicketId = id, OrganizationId = result.OrganizationId, IdempotencyKey = key,
                EventType = "Draft" + input.Verdict, PayloadJson = JsonSerializer.Serialize(new { run })
            });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        staff.MapGet("/insights", async (IApplicationDbContext db, IConfiguration config, CancellationToken ct) =>
        {
            var start = DateTimeOffset.UtcNow.AddDays(-30);
            var runs = db.AiRuns.Where(a => a.CreatedAt >= start);
            var tokens = await runs.SumAsync(a => (long)a.TokenUsageTotal, ct);
            var rate = config.GetValue<decimal?>("AI:BlendedUsdPerMillionTokens");
            var events = db.TicketEvents.Where(e => e.CreatedAt >= start);
            var feedback = await events.Where(e => e.EventType.StartsWith("Draft"))
                .GroupBy(e => e.EventType).Select(g => new { Name = g.Key, Total = g.Count() }).ToDictionaryAsync(g => g.Name, g => g.Total, ct);
            var scores = await events.Where(e => e.EventType == "CustomerRating").Select(e => e.PayloadJson).ToListAsync(ct);
            return Results.Ok(new { runs = await runs.CountAsync(ct), tokens, estimatedUsd = tokens * rate / 1000000,
                feedback, ratings = scores.Count, csat = scores.Select(s => (double?)int.Parse(s)).Average() });
        });

        var admin = staff.MapGroup("/organization").RequireAuthorization("OrganizationAdmin");
        admin.MapPut("/retention", async (Retention input, HttpContext context, IApplicationDbContext db,
            ITenantContext tenant, CancellationToken ct) =>
        {
            if (input.Days is < 1 or > 3650) return Results.BadRequest();
            if (tenant.OrganizationId is not { } org) return Results.Unauthorized();
            // Record policy revisions without deleting content or overwriting an earlier decision.
            db.AuditLogs.Add(new AuditLog
            {
                OrganizationId = org, UserId = Guid.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!),
                Action = "RetentionReviewUpdated", ResourceType = "Organization", ResourceId = org.ToString(),
                DetailsJson = JsonSerializer.Serialize(input)
            });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        admin.MapGet("/retention", async (IApplicationDbContext db, CancellationToken ct) =>
        {
            var json = await db.AuditLogs.Where(a => a.Action == "RetentionReviewUpdated")
                .OrderByDescending(a => a.Timestamp).Select(a => a.DetailsJson).FirstOrDefaultAsync(ct);
            var days = json == null ? 365 : JsonSerializer.Deserialize<Retention>(json)!.Days;
            var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
            var due = db.Tickets.Where(t => t.Status == TicketStatus.Closed && t.UpdatedAt < cutoff);
            var count = await due.CountAsync(ct);
            var oldest = await due.OrderBy(t => t.UpdatedAt).Take(100)
                .Select(t => new { t.Id, t.TicketNumber, t.UpdatedAt }).ToListAsync(ct);
            return Results.Ok(new { days, count, oldest });
        });
        admin.MapGet("/audit", async (string? q, int? page, IApplicationDbContext db, CancellationToken ct) =>
        {
            var query = db.AuditLogs.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim().ToLowerInvariant();
                query = query.Where(a => a.Action.ToLower().Contains(term) || a.ResourceId.ToLower().Contains(term)
                    || a.ResourceType.ToLower().Contains(term));
            }
            return await query.OrderByDescending(a => a.Timestamp).ThenBy(a => a.Id)
                .Skip((Math.Clamp(page ?? 1, 1, 1000000) - 1) * 25).Take(26)
                .Select(a => new { a.Id, a.Action, a.ResourceType, a.ResourceId, a.Timestamp, a.UserId }).ToListAsync(ct);
        });
        admin.MapPatch("/users/{id:guid}/access", async (Guid id, AccessChange input, HttpContext context,
            IApplicationDbContext db, CancellationToken ct) =>
        {
            var actor = Guid.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
            if (user == null) return Results.NotFound();
            if (actor == id || user.Status == "Invited" || !Enum.IsDefined(input.Role) ||
                (input.Role == UserRole.Customer) != user.CustomerId.HasValue) return Results.BadRequest();
            user.Role = input.Role;
            user.Status = input.Active ? "Active" : "Disabled";
            foreach (var token in await db.RefreshTokens.Where(t => t.UserId == id && t.RevokedAt == null).ToListAsync(ct))
                token.RevokedAt = DateTimeOffset.UtcNow;
            db.AuditLogs.Add(new AuditLog
            {
                OrganizationId = user.OrganizationId, UserId = actor, Action = "AccessChanged",
                ResourceType = "User", ResourceId = id.ToString(), DetailsJson = JsonSerializer.Serialize(input)
            });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }
}
