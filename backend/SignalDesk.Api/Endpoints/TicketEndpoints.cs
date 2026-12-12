using MediatR;
using Microsoft.AspNetCore.Mvc;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Tickets.Commands;
using SignalDesk.Application.Features.Tickets.DTOs;
using SignalDesk.Application.Features.Tickets.Queries;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using System.Net.Mail;

namespace SignalDesk.Api.Endpoints;

public static class TicketEndpoints
{
    public static void MapTicketEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/tickets")
            .WithTags("Tickets")
            .RequireAuthorization("SupportStaff")
            .AddEndpointFilter(async (invocation, next) =>
            {
                var context = invocation.HttpContext;
                if (!HttpMethods.IsGet(context.Request.Method) && context.Request.Headers.TryGetValue("If-Match", out var header)
                    && Guid.TryParse(context.Request.RouteValues["id"]?.ToString(), out var id))
                {
                    if (!uint.TryParse(header.ToString().Trim('"'), out var expected)) return Results.BadRequest();
                    // Keep this row tracked for the command, so EF also checks changes during the request.
                    var db = context.RequestServices.GetRequiredService<IApplicationDbContext>();
                    var row = await db.Tickets.SingleOrDefaultAsync(t => t.Id == id, context.RequestAborted);
                    if (row == null) return Results.NotFound();
                    if (row.Version != expected) return Results.Conflict(new { detail = "Ticket changed. Reload before saving." });
                }
                return await next(invocation);
            });

        // GET /api/v1/tickets
        group.MapGet("/", async (
            [FromQuery] int page,
            [FromQuery] int pageSize,
            [FromQuery] TicketStatus? status,
            [FromQuery] TicketPriority? priority,
            [FromQuery] Guid? assignedAgentId,
            [FromQuery] string? view, [FromQuery] Guid? teamId,
            [FromQuery] DateTimeOffset? since, [FromQuery] string? search,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new GetTicketsQuery(
                    page <= 0 ? 1 : page,
                    pageSize <= 0 ? 20 : pageSize,
                    status,
                    priority,
                    assignedAgentId, view, teamId, since, search),
                ct);

            return Results.Ok(result);
        })
        .WithName("GetTickets")
        .WithSummary("List tickets with pagination and filters")
        .Produces<PagedResult<TicketDto>>();

        group.MapGet("/search", async (
            [FromQuery] string q,
            [FromQuery] int page,
            [FromQuery] int pageSize,
            [FromQuery] TicketStatus? status,
            [FromQuery] TicketPriority? priority,
            [FromQuery] Guid? assignedAgentId,
            ITenantContext tenant,
            ITicketSearchService search,
            CancellationToken ct) =>
        {
            if (!tenant.OrganizationId.HasValue)
                return Results.Unauthorized();
            var result = await search.SearchAsync(
                tenant.OrganizationId.Value, q ?? string.Empty, page <= 0 ? 1 : page,
                pageSize <= 0 ? 20 : pageSize,
                new TicketSearchFilters(status?.ToString(), priority?.ToString(), assignedAgentId), ct);
            return Results.Ok(result);
        })
        .WithName("SearchTickets")
        .WithSummary("Search tickets through OpenSearch with a PostgreSQL fallback")
        .Produces<PagedResult<TicketDto>>();

        // GET /api/v1/tickets/{id}
        group.MapGet("/{id:guid}", async (Guid id, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetTicketByIdQuery(id), ct);
            return Results.Ok(new ApiResponse<TicketDto> { Data = result });
        })
        .WithName("GetTicketById")
        .WithSummary("Get a ticket by ID")
        .Produces<ApiResponse<TicketDto>>()
        .Produces(StatusCodes.Status404NotFound);

        // GET /api/v1/tickets/{id}/messages
        group.MapGet("/{id:guid}/messages", async (Guid id, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetTicketMessagesQuery(id), ct);
            return Results.Ok(new ApiResponse<IReadOnlyList<TicketMessageDto>> { Data = result });
        })
        .WithName("GetTicketMessages")
        .WithSummary("Get all messages on a ticket")
        .Produces<ApiResponse<IReadOnlyList<TicketMessageDto>>>()
        .Produces(StatusCodes.Status404NotFound);

        // GET /api/v1/tickets/{id}/ai-runs
        group.MapGet("/{id:guid}/ai-runs", async (Guid id, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetTicketAiRunsQuery(id), ct);
            return Results.Ok(new ApiResponse<IReadOnlyList<AiRunDto>> { Data = result });
        })
        .WithName("GetTicketAiRuns")
        .WithSummary("Get AI analysis runs for a ticket")
        .Produces<ApiResponse<IReadOnlyList<AiRunDto>>>()
        .Produces(StatusCodes.Status404NotFound);

        // POST /api/v1/tickets
        group.MapPost("/", async ([FromBody] CreateTicketCommand command, HttpContext context, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command with { IdempotencyKey = context.Request.Headers["Idempotency-Key"].FirstOrDefault() }, ct);
            return Results.Created($"/api/v1/tickets/{result.Id}", new ApiResponse<TicketDto> { Data = result });
        })
        .WithName("CreateTicket")
        .WithSummary("Create a new support ticket")
        .Produces<ApiResponse<TicketDto>>(StatusCodes.Status201Created)
        .Produces(StatusCodes.Status400BadRequest);

        // PUT /api/v1/tickets/{id}/assignment
        group.MapPut("/{id:guid}/assignment", async (
            Guid id,
            [FromBody] AssignTicketRequest request,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new AssignTicketCommand(id, request.AgentId, request.TeamId), ct);
            return Results.Ok(new ApiResponse<TicketDto> { Data = result });
        })
        .WithName("AssignTicket")
        .WithSummary("Assign a ticket to an agent or team")
        .RequireAuthorization("TicketAssignment")
        .Produces<ApiResponse<TicketDto>>()
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict);

        // POST /api/v1/tickets/{id}/messages
        group.MapPost("/{id:guid}/messages", async (
            Guid id,
            [FromBody] AddTicketMessageRequest request,
            IMediator mediator,
            HttpContext context,
            CancellationToken ct) =>
        {
            if (request.MessageType is not (MessageType.AgentReply or MessageType.InternalNote))
                throw new SignalDesk.Application.Common.Exceptions.ValidationException(
                    new[] { new FluentValidation.Results.ValidationFailure(nameof(request.MessageType), "Support users can post an agent reply or internal note.") });

            var senderUserId = Guid.TryParse(
                context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
                out var actorId)
                ? actorId
                : (Guid?)null;

            var command = new AddTicketMessageCommand(
                id,
                senderUserId,
                "Agent",
                request.MessageType,
                request.MessageType == MessageType.AgentReply,
                request.Body,
                context.Request.Headers["Idempotency-Key"].FirstOrDefault());

            var result = await mediator.Send(command, ct);
            return Results.Created($"/api/v1/tickets/{id}/messages/{result.Id}", new ApiResponse<TicketMessageDto> { Data = result });
        })
        .WithName("AddTicketMessage")
        .WithSummary("Post a message or reply on a ticket")
        .Produces<ApiResponse<TicketMessageDto>>(StatusCodes.Status201Created)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound);

        // POST /api/v1/tickets/{id}/resolve
        group.MapPost("/{id:guid}/resolve", async (
            Guid id,
            [FromBody] ResolveTicketRequest request,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new ResolveTicketCommand(id, request.ResolutionCategory, request.ResolutionNotes), ct);
            return Results.Ok(new ApiResponse<TicketDto> { Data = result });
        })
        .WithName("ResolveTicket")
        .WithSummary("Mark a ticket as resolved")
        .Produces<ApiResponse<TicketDto>>()
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict);

        // POST /api/v1/tickets/{id}/start
        group.MapPost("/{id:guid}/start", async (Guid id, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new StartWorkCommand(id), ct);
            return Results.Ok(new ApiResponse<TicketDto> { Data = result });
        })
        .WithName("StartWork")
        .WithSummary("Move a ticket from Open or Assigned to InProgress")
        .Produces<ApiResponse<TicketDto>>()
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict);

        // POST /api/v1/tickets/{id}/escalate
        group.MapPost("/{id:guid}/escalate", async (
            Guid id,
            [FromBody] EscalateTicketRequest request,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new EscalateTicketCommand(id, request.Reason), ct);
            return Results.Ok(new ApiResponse<TicketDto> { Data = result });
        })
        .WithName("EscalateTicket")
        .WithSummary("Escalate an InProgress ticket")
        .RequireAuthorization("TicketAssignment")
        .Produces<ApiResponse<TicketDto>>()
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict);

        // POST /api/v1/tickets/{id}/reopen
        group.MapPost("/{id:guid}/reopen", async (
            Guid id,
            [FromBody] ReopenTicketRequest request,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new ReopenTicketCommand(id, request.Reason), ct);
            return Results.Ok(new ApiResponse<TicketDto> { Data = result });
        })
        .WithName("ReopenTicket")
        .WithSummary("Reopen a Resolved ticket within the 48-hour window")
        .Produces<ApiResponse<TicketDto>>()
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict);
    }
}

// ---------------------
// Request DTOs
// ---------------------
public record AssignTicketRequest(Guid? AgentId, Guid? TeamId);
public record AddTicketMessageRequest(MessageType MessageType, string Body);
public record ResolveTicketRequest(string ResolutionCategory, string ResolutionNotes);
public record EscalateTicketRequest(string Reason);
public record ReopenTicketRequest(string Reason);
