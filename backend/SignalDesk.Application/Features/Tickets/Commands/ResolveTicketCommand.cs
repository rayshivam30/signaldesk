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
public record ResolveTicketCommand(
    Guid TicketId,
    string ResolutionCategory,
    string ResolutionNotes
) : IRequest<TicketDto>;

// ---------------------
// Validator
// ---------------------
public class ResolveTicketCommandValidator : AbstractValidator<ResolveTicketCommand>
{
    public ResolveTicketCommandValidator()
    {
        RuleFor(x => x.TicketId).NotEmpty();
        RuleFor(x => x.ResolutionCategory).NotEmpty().MaximumLength(100).WithMessage("Resolution category is required.");
        RuleFor(x => x.ResolutionNotes).NotEmpty().MaximumLength(2000).WithMessage("Resolution notes are required.");
    }
}

// ---------------------
// Handler
// ---------------------
public class ResolveTicketCommandHandler : IRequestHandler<ResolveTicketCommand, TicketDto>
{
    private readonly IApplicationDbContext _db;

    public ResolveTicketCommandHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<TicketDto> Handle(ResolveTicketCommand request, CancellationToken cancellationToken)
    {
        var ticket = await _db.Tickets
            .Include(t => t.Customer)
            .Include(t => t.AssignedAgent)
            .Include(t => t.AssignedTeam)
            .FirstOrDefaultAsync(t => t.Id == request.TicketId, cancellationToken);

        if (ticket is null)
            throw new NotFoundException(nameof(Ticket), request.TicketId);

        if (ticket.Status is not (TicketStatus.InProgress or TicketStatus.Escalated or TicketStatus.WaitingForCustomer))
            throw new ConflictException($"Cannot resolve a ticket in '{ticket.Status}' status.");

        var previousStatus = ticket.Status;
        ticket.Status = TicketStatus.Resolved;
        ticket.ResolvedAt = DateTimeOffset.UtcNow;
        ticket.ResolutionSlaPausedAt = null;

        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            EventType = "TicketResolved",
            PayloadJson = System.Text.Json.JsonSerializer.Serialize(new { from = previousStatus.ToString(), category = request.ResolutionCategory, notes = request.ResolutionNotes })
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
