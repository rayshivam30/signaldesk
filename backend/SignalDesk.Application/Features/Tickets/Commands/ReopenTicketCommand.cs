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
/// Uses the same configured deadline as automatic closure.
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
    private readonly ReopenPolicy _policy;

    private readonly IApplicationDbContext _db;
    private readonly ISlaPolicyService _slaPolicy;

    public ReopenTicketCommandHandler(IApplicationDbContext db, ISlaPolicyService slaPolicy, ReopenPolicy? policy = null)
    {
        _db = db;
        _slaPolicy = slaPolicy;
        _policy = policy ?? new();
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

        await TicketLifecycle.ReopenAsync(ticket, _db, _slaPolicy, _policy, request.Reason, cancellationToken);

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
            ticket.CreatedAt, ticket.UpdatedAt) { Version = ticket.Version, ResolutionSlaPausedAt = ticket.ResolutionSlaPausedAt };
    }
}
