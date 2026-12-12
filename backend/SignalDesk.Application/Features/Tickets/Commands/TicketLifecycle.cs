using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Application.Features.Tickets.Commands;

public sealed record ReopenPolicy(int IdleHours = 48)
{
    public TimeSpan Window => TimeSpan.FromHours(Math.Clamp(IdleHours, 1, 24 * 365));
}

internal static class TicketLifecycle
{
    internal static async Task ReopenAsync(Ticket ticket, IApplicationDbContext db, ISlaPolicyService sla,
        ReopenPolicy policy, string reason, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (ticket.Status != TicketStatus.Resolved || ticket.ResolvedAt is not { } at || now - at >= policy.Window)
            throw new ConflictException("This ticket cannot be reopened. Start a new request to continue.");
        var deadlines = await sla.GetDeadlinesAsync(ticket.OrganizationId, ticket.Priority,
            ticket.Customer!.Tier, now, ct);
        ticket.Status = TicketStatus.InProgress;
        ticket.ResolvedAt = null;
        ticket.ResolutionSlaPausedAt = null;
        ticket.ResolutionSlaPausedSeconds = 0;
        ticket.ResolutionDeadline = deadlines.ResolutionDeadline;
        var change = new TicketEvent
        {
            TicketId = ticket.Id, OrganizationId = ticket.OrganizationId, EventType = "TicketReopened",
            PayloadJson = System.Text.Json.JsonSerializer.Serialize(new { from = "Resolved", to = "InProgress", reason })
        };
        db.TicketEvents.Add(change);
        db.Notifications.Add(new UserNotification
        {
            TicketId = ticket.Id, OrganizationId = ticket.OrganizationId, EventType = change.EventType,
            IdempotencyKey = change.Id.ToString("N"), Title = $"Ticket #{ticket.TicketNumber} reopened",
            Message = ticket.Subject
        });
    }
}
