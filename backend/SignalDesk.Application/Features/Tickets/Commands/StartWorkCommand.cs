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
/// Transition a ticket from Open or Assigned → InProgress when an agent claims it.
/// </summary>
public record StartWorkCommand(Guid TicketId) : IRequest<TicketDto>;

// ---------------------
// Validator
// ---------------------
public class StartWorkCommandValidator : AbstractValidator<StartWorkCommand>
{
    public StartWorkCommandValidator()
    {
        RuleFor(x => x.TicketId).NotEmpty();
    }
}

// ---------------------
// Handler
// ---------------------
public class StartWorkCommandHandler : IRequestHandler<StartWorkCommand, TicketDto>
{
    private readonly IApplicationDbContext _db;

    public StartWorkCommandHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<TicketDto> Handle(StartWorkCommand request, CancellationToken cancellationToken)
    {
        var ticket = await _db.Tickets
            .Include(t => t.Customer)
            .Include(t => t.AssignedAgent)
            .Include(t => t.AssignedTeam)
            .FirstOrDefaultAsync(t => t.Id == request.TicketId, cancellationToken);

        if (ticket is null)
            throw new NotFoundException(nameof(Ticket), request.TicketId);

        if (ticket.Status is not (TicketStatus.Open or TicketStatus.Assigned))
            throw new ConflictException(
                $"Cannot start work on a ticket in '{ticket.Status}' status. " +
                "Only Open or Assigned tickets can be moved to InProgress.");

        var previousStatus = ticket.Status;
        ticket.Status = TicketStatus.InProgress;

        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            EventType = "TicketStatusChanged",
            PayloadJson = $"{{\"from\":\"{previousStatus}\",\"to\":\"InProgress\",\"reason\":\"StartWork\"}}"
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
