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
/// Escalate a ticket from InProgress → Escalated.
/// Requires an escalation reason per the lifecycle spec.
/// </summary>
public record EscalateTicketCommand(Guid TicketId, string Reason) : IRequest<TicketDto>;

// ---------------------
// Validator
// ---------------------
public class EscalateTicketCommandValidator : AbstractValidator<EscalateTicketCommand>
{
    public EscalateTicketCommandValidator()
    {
        RuleFor(x => x.TicketId).NotEmpty();
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("An escalation reason is required.")
            .MaximumLength(1000).WithMessage("Escalation reason must be under 1,000 characters.");
    }
}

// ---------------------
// Handler
// ---------------------
public class EscalateTicketCommandHandler : IRequestHandler<EscalateTicketCommand, TicketDto>
{
    private readonly IApplicationDbContext _db;

    public EscalateTicketCommandHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<TicketDto> Handle(EscalateTicketCommand request, CancellationToken cancellationToken)
    {
        var ticket = await _db.Tickets
            .Include(t => t.Customer)
            .Include(t => t.AssignedAgent)
            .Include(t => t.AssignedTeam)
            .FirstOrDefaultAsync(t => t.Id == request.TicketId, cancellationToken);

        if (ticket is null)
            throw new NotFoundException(nameof(Ticket), request.TicketId);

        if (ticket.Status is not TicketStatus.InProgress)
            throw new ConflictException(
                $"Only InProgress tickets can be escalated. Current status: '{ticket.Status}'.");

        ticket.Status = TicketStatus.Escalated;

        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            EventType = "TicketEscalated",
            PayloadJson = $"{{\"from\":\"InProgress\",\"to\":\"Escalated\",\"reason\":{System.Text.Json.JsonSerializer.Serialize(request.Reason)}}}"
        });

        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            EventType = "TicketStatusChanged",
            PayloadJson = $"{{\"from\":\"InProgress\",\"to\":\"Escalated\"}}"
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
            ticket.CreatedAt, ticket.UpdatedAt) { Version = ticket.Version, ResolutionSlaPausedAt = ticket.ResolutionSlaPausedAt };
    }
}
