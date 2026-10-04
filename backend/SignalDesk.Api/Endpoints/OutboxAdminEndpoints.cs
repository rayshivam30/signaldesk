using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Api.Endpoints;

public static class OutboxAdminEndpoints
{
    public static void MapOutboxAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin/outbox").WithTags("Operations").RequireAuthorization("OrganizationAdmin");
        group.MapGet("/failed", async (IApplicationDbContext db, CancellationToken ct) =>
        {
            var failed = await db.OutboxMessages.AsNoTracking().Where(message => message.Status == "Failed")
                .OrderBy(message => message.CreatedAt).Take(100)
                .Select(message => new FailedOutboxDto(message.Id, message.EventType, message.AggregateType,
                    message.AggregateId, message.CorrelationId, message.RetryCount, message.CreatedAt))
                .ToListAsync(ct);
            return Results.Ok(failed);
        }).WithSummary("List failed outbox events without exposing their payloads");

        group.MapPost("/{id:guid}/replay", async (
            Guid id,
            ReplayOutboxRequest request,
            IApplicationDbContext db,
            ITenantContext tenant,
            HttpContext context,
            CancellationToken ct) =>
        {
            if (!tenant.OrganizationId.HasValue) return Results.Unauthorized();
            var message = await db.OutboxMessages.FirstOrDefaultAsync(item => item.Id == id, ct);
            if (message is null) return Results.NotFound();
            if (!string.Equals(message.Status, "Failed", StringComparison.Ordinal))
                return Results.Conflict(new { title = "Only failed messages can be replayed." });
            if (!string.Equals(request.ExpectedCorrelationId, message.CorrelationId, StringComparison.Ordinal) ||
                !string.Equals(request.ExpectedEventType, message.EventType, StringComparison.Ordinal))
                return Results.Conflict(new { title = "The reviewed event details no longer match this message." });

            message.Status = "Pending";
            message.RetryCount = 0;
            message.ErrorMessage = null;
            message.ProcessedAt = null;
            db.AuditLogs.Add(new AuditLog
            {
                OrganizationId = tenant.OrganizationId.Value,
                UserId = Guid.TryParse(context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var actor) ? actor : null,
                Action = "OutboxMessageReplayRequested",
                ResourceType = "OutboxMessage",
                ResourceId = message.Id.ToString(),
                DetailsJson = System.Text.Json.JsonSerializer.Serialize(new { message.EventType, message.CorrelationId }),
                IpAddress = context.Connection.RemoteIpAddress?.ToString() ?? "unknown"
            });
            await db.SaveChangesAsync(ct);
            return Results.Accepted(value: new { message.Id, message.Status });
        }).WithSummary("Replay one reviewed failed outbox event");
    }
}

public sealed record ReplayOutboxRequest(string ExpectedEventType, string ExpectedCorrelationId);
public sealed record FailedOutboxDto(Guid Id, string EventType, string AggregateType, string AggregateId,
    string CorrelationId, int RetryCount, DateTimeOffset CreatedAt);
