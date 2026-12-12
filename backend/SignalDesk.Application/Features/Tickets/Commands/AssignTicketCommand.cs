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
public record AssignTicketCommand(
    Guid TicketId,
    Guid? AgentId,
    Guid? TeamId
) : IRequest<TicketDto>;

// ---------------------
// Validator
// ---------------------
public class AssignTicketCommandValidator : AbstractValidator<AssignTicketCommand>
{
    public AssignTicketCommandValidator()
    {
        RuleFor(x => x.TicketId).NotEmpty();
        RuleFor(x => x).Must(x => x.AgentId.HasValue || x.TeamId.HasValue)
            .WithMessage("At least an agent or a team must be specified for assignment.");
    }
}

// ---------------------
// Handler
// ---------------------
public class AssignTicketCommandHandler : IRequestHandler<AssignTicketCommand, TicketDto>
{
    private readonly IApplicationDbContext _db;

    public AssignTicketCommandHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<TicketDto> Handle(AssignTicketCommand request, CancellationToken cancellationToken)
    {
        var ticket = await _db.Tickets
            .Include(t => t.Customer)
            .Include(t => t.AssignedAgent)
            .Include(t => t.AssignedTeam)
            .FirstOrDefaultAsync(t => t.Id == request.TicketId, cancellationToken);

        if (ticket is null)
            throw new NotFoundException(nameof(Ticket), request.TicketId);

        if (ticket.Status is TicketStatus.Resolved or TicketStatus.Closed)
            throw new ConflictException($"Cannot assign a ticket in '{ticket.Status}' status.");

        // Validate agent belongs to same tenant
        if (request.AgentId.HasValue)
        {
            var agentExists = await _db.Users
                .AnyAsync(u => u.Id == request.AgentId.Value && u.Status == "Active" && u.Role != UserRole.Customer, cancellationToken);
            if (!agentExists)
                throw new NotFoundException(nameof(User), request.AgentId.Value);
        }

        // Validate team belongs to same tenant
        if (request.TeamId.HasValue)
        {
            var teamExists = await _db.Teams
                .AnyAsync(t => t.Id == request.TeamId.Value, cancellationToken);
            if (!teamExists)
                throw new NotFoundException(nameof(Team), request.TeamId.Value);
        }

        var previousStatus = ticket.Status;
        ticket.AssignedAgentId = request.AgentId ?? ticket.AssignedAgentId;
        ticket.AssignedTeamId = request.TeamId ?? ticket.AssignedTeamId;
        if (previousStatus == TicketStatus.Open) ticket.Status = TicketStatus.Assigned;

        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            EventType = "TicketAssigned",
            PayloadJson = $"{{\"agentId\":\"{request.AgentId}\",\"teamId\":\"{request.TeamId}\",\"previousStatus\":\"{previousStatus}\"}}"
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
