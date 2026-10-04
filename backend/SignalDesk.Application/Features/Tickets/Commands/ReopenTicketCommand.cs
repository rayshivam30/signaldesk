using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Tickets.DTOs;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Application.Features.Tickets.Commands;

// ---------------------
// Command Definition
// ---------------------
/// <summary>
/// Reopen a Resolved ticket back to InProgress.
/// The lifecycle spec allows reopening within a configured window (e.g. 48 hours).
/// This command enforces a 48-hour window from ResolvedAt.
/// </summary>
public record ReopenTicketCommand(Guid TicketId, string Reason) : IRequest<TicketDto>;

// ---------------------
// Validator
// ---------------------
public class ReopenTicketCommandValidator : AbstractValidator<ReopenTicketCommand>
{
    public ReopenTicketCommandValidator()
    {
        RuleFor(x => x.TicketId).NotEmpty();
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("A reason for reopening is required.")
            .MaximumLength(1000).WithMessage("Reopen reason must be under 1,000 characters.");
    }
}

// ---------------------
// Handler
// ---------------------
public class ReopenTicketCommandHandler : IRequestHandler<ReopenTicketCommand, TicketDto>
{
    private static readonly TimeSpan ReopenWindow = TimeSpan.FromHours(48);

    private readonly IApplicationDbContext _db;
    private readonly ISlaPolicyService _slaPolicy;

    public ReopenTicketCommandHandler(IApplicationDbContext db, ISlaPolicyService slaPolicy)
    {
        _db = db;
        _slaPolicy = slaPolicy;
    }

    public async Task<TicketDto> Handle(ReopenTicketCommand request, CancellationToken cancellationToken)
    {
        var ticket = await _db.Tickets
            .Include(t => t.Customer)
            .Include(t => t.AssignedAgent)
            .Include(t => t.AssignedTeam)
            .FirstOrDefaultAsync(t => t.Id == request.TicketId, cancellationToken);

        if (ticket is null)
            throw new NotFoundException(nameof(Ticket), request.TicketId);

        if (ticket.Status is not TicketStatus.Resolved)
            throw new ConflictException(
                $"Only Resolved tickets can be reopened. Current status: '{ticket.Status}'.");

        // Guard: reopening window
        if (ticket.ResolvedAt.HasValue &&
            DateTimeOffset.UtcNow - ticket.ResolvedAt.Value > ReopenWindow)
        {
            throw new ConflictException(
                "The 48-hour reopen window has passed. Use a new ticket to continue this issue.");
        }

        ticket.Status = TicketStatus.InProgress;
        ticket.ResolvedAt = null;
        ticket.ResolutionSlaPausedAt = null;
        ticket.ResolutionSlaPausedSeconds = 0;
        if (ticket.Customer is not null)
        {
            var deadlines = await _slaPolicy.GetDeadlinesAsync(ticket.OrganizationId, ticket.Priority,
                ticket.Customer.Tier, DateTimeOffset.UtcNow, cancellationToken);
            ticket.ResolutionDeadline = deadlines.ResolutionDeadline;
        }

        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            EventType = "TicketReopened",
            PayloadJson = $"{{\"from\":\"Resolved\",\"to\":\"InProgress\",\"reason\":{System.Text.Json.JsonSerializer.Serialize(request.Reason)}}}"
        });

        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            EventType = "TicketStatusChanged",
            PayloadJson = $"{{\"from\":\"Resolved\",\"to\":\"InProgress\"}}"
        });

        await _db.SaveChangesAsync(cancellationToken);

        return new TicketDto(
            ticket.Id, ticket.TicketNumber, ticket.OrganizationId,
            ticket.CustomerId, ticket.Customer!.Name, ticket.Customer!.Email,
            ticket.AssignedAgentId, ticket.AssignedAgent?.FullName,
            ticket.AssignedTeamId, ticket.AssignedTeam?.Name,
            ticket.Subject, ticket.Description,
            ticket.Status, ticket.Priority,
            ticket.FirstResponseDeadline, ticket.ResolutionDeadline,
            ticket.FirstRespondedAt, ticket.ResolvedAt,
            ticket.CreatedAt, ticket.UpdatedAt);
    }
}
