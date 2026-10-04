using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;

namespace SignalDesk.Api.Endpoints;

public static class NotificationEndpoints
{
    public static void MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/notifications")
            .WithTags("Notifications")
            .RequireAuthorization("SupportStaff");

        group.MapGet("/", async (IApplicationDbContext db, CancellationToken cancellationToken) =>
            {
                var notifications = await db.Notifications.AsNoTracking()
                    .OrderByDescending(notification => notification.CreatedAt)
                    .Take(100)
                    .Select(notification => new NotificationDto(notification.Id, notification.TicketId,
                        notification.EventType, notification.Title, notification.Message,
                        notification.CreatedAt, notification.ReadAt))
                    .ToListAsync(cancellationToken);
                return Results.Ok(new ApiResponse<IReadOnlyList<NotificationDto>> { Data = notifications });
            })
            .WithSummary("List recent organization SLA notifications");

        group.MapPut("/{id:guid}/read", async (
                Guid id, IApplicationDbContext db, CancellationToken cancellationToken) =>
            {
                var notification = await db.Notifications.FirstOrDefaultAsync(
                    item => item.Id == id, cancellationToken);
                if (notification is null)
                    throw new NotFoundException("Notification", id);
                notification.ReadAt ??= DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                return Results.Ok(new ApiResponse<NotificationDto>
                {
                    Data = new NotificationDto(notification.Id, notification.TicketId, notification.EventType,
                        notification.Title, notification.Message, notification.CreatedAt, notification.ReadAt)
                });
            })
            .WithSummary("Mark an organization notification as read");
    }
}

public sealed record NotificationDto(Guid Id, Guid TicketId, string EventType, string Title,
    string Message, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);
