using System.Security.Claims;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Tickets.Commands;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Api.Endpoints;

public static class CustomerPortalEndpoints
{
    public static void MapCustomerPortalEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/portal/tickets")
            .WithTags("Customer portal")
            .RequireAuthorization("CustomerPortal");

        group.MapGet("/", async (int? page, HttpContext context, IApplicationDbContext db, CancellationToken ct) =>
        {
            var customerId = await CustomerId(context, db, ct);
            if (customerId is null) return Results.Forbid();
            var query = db.Tickets.AsNoTracking()
                .Where(ticket => ticket.CustomerId == customerId)
                .OrderByDescending(ticket => ticket.CreatedAt).ThenByDescending(ticket => ticket.Id);
            var tickets = await query.Skip((Math.Clamp(page ?? 1, 1, 1000000) - 1) * 20).Take(21)
                .Select(ticket => new { ticket.Id, ticket.TicketNumber, ticket.Subject, ticket.Status, ticket.Priority, ticket.CreatedAt, ticket.UpdatedAt })
                .ToListAsync(ct);
            context.Response.Headers["X-Has-More"] = (tickets.Count > 20).ToString();
            return Results.Ok(tickets.Take(20));
        }).WithSummary("List the authenticated customer's tickets");

        group.MapGet("/{ticketId:guid}", async (Guid ticketId, HttpContext context, IApplicationDbContext db, CancellationToken ct) =>
        {
            var customerId = await CustomerId(context, db, ct);
            if (customerId is null) return Results.Forbid();
            var ticket = await db.Tickets.AsNoTracking()
                .Where(candidate => candidate.Id == ticketId && candidate.CustomerId == customerId)
                .Select(candidate => new
                {
                    candidate.Id, candidate.TicketNumber, candidate.Subject, candidate.Description,
                    candidate.Status, candidate.ResolvedAt, candidate.Priority, candidate.CreatedAt, candidate.UpdatedAt,
                    Rating = candidate.Events.Where(e => e.EventType == "CustomerRating").OrderByDescending(e => e.CreatedAt).Select(e => e.PayloadJson).FirstOrDefault(),
                    Messages = candidate.Messages.Where(message => message.IsCustomerVisible)
                        .OrderBy(message => message.CreatedAt)
                        .Select(message => new { message.Id, message.SenderType, message.Body, message.CreatedAt })
                })
                .SingleOrDefaultAsync(ct);
            return ticket is null ? Results.NotFound() : Results.Ok(ticket);
        }).WithSummary("Read a customer's ticket and public replies only");

        group.MapPost("/", async (CreatePortalTicketRequest request, HttpContext context, IApplicationDbContext db, IMediator mediator, CancellationToken ct) =>
        {
            var customerId = await CustomerId(context, db, ct);
            if (customerId is null) return Results.Forbid();
            var result = await mediator.Send(new CreateTicketCommand(customerId.Value, request.Subject, request.Description,
                request.Priority, context.Request.Headers["Idempotency-Key"].FirstOrDefault()), ct);
            return Results.Created($"/api/v1/portal/tickets/{result.Id}", new { result.Id, result.TicketNumber, result.Subject, result.Status, result.Priority, result.CreatedAt });
        }).WithSummary("Create a ticket as the signed-in customer");

        group.MapPost("/{ticketId:guid}/messages", async (Guid ticketId, PortalMessageRequest request, HttpContext context, IApplicationDbContext db, IMediator mediator, CancellationToken ct) =>
        {
            var customerId = await CustomerId(context, db, ct);
            if (customerId is null) return Results.Forbid();
            if (!await db.Tickets.AnyAsync(ticket => ticket.Id == ticketId && ticket.CustomerId == customerId, ct))
                return Results.NotFound();
            var senderId = Guid.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new AddTicketMessageCommand(ticketId, senderId, "Customer",
                MessageType.CustomerMessage, true, request.Body,
                context.Request.Headers["Idempotency-Key"].FirstOrDefault()), ct);
            return Results.Created($"/api/v1/portal/tickets/{ticketId}/messages/{result.Id}",
                new { result.Id, result.SenderType, result.Body, result.CreatedAt });
        }).WithSummary("Reply to a customer's own ticket");

        group.MapPost("/{ticketId:guid}/rating", async (Guid ticketId, RatingRequest request, HttpContext context, IApplicationDbContext db, CancellationToken ct) =>
        {
            var customerId = await CustomerId(context, db, ct);
            if (customerId is null) return Results.Forbid();
            var ticket = await db.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId && t.CustomerId == customerId, ct);
            if (ticket is null) return Results.NotFound();
            if (request.Score is < 1 or > 5 || ticket.Status is not (TicketStatus.Resolved or TicketStatus.Closed)) return Results.BadRequest();
            if (await db.TicketEvents.AnyAsync(e => e.TicketId == ticket.Id && e.EventType == "CustomerRating", ct)) return Results.Conflict();
            db.TicketEvents.Add(new SignalDesk.Domain.Entities.TicketEvent
            {
                TicketId = ticket.Id, OrganizationId = ticket.OrganizationId, EventType = "CustomerRating",
                IdempotencyKey = "rating", PayloadJson = request.Score.ToString()
            });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    public record RatingRequest(int Score);

    internal static async Task<Guid?> CustomerId(HttpContext context, IApplicationDbContext db, CancellationToken ct)
    {
        var userValue = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userValue, out var userId)) return null;
        return await db.Users.Where(user => user.Id == userId && user.Status == "Active")
            .Select(user => user.CustomerId).SingleOrDefaultAsync(ct);
    }
}

public sealed record CreatePortalTicketRequest(string Subject, string Description, TicketPriority Priority = TicketPriority.Medium);
public sealed record PortalMessageRequest(string Body);
