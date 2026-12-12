using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Tickets.DTOs;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Features.Tickets.Queries;

// ---------------------
// Query Definition
// ---------------------
public record GetTicketByIdQuery(Guid TicketId) : IRequest<TicketDto>;

// ---------------------
// Handler
// ---------------------
public class GetTicketByIdQueryHandler : IRequestHandler<GetTicketByIdQuery, TicketDto>
{
    private readonly IApplicationDbContext _db;

    public GetTicketByIdQueryHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<TicketDto> Handle(GetTicketByIdQuery request, CancellationToken cancellationToken)
    {
        var ticket = await _db.Tickets
            .AsNoTracking()
            .Include(t => t.Customer)
            .Include(t => t.AssignedAgent)
            .Include(t => t.AssignedTeam)
            .Where(t => t.Id == request.TicketId)
            .Select(t => new TicketDto(
                t.Id,
                t.TicketNumber,
                t.OrganizationId,
                t.CustomerId,
                t.Customer!.Name,
                t.Customer!.Email,
                t.AssignedAgentId,
                t.AssignedAgent != null ? t.AssignedAgent.FullName : null,
                t.AssignedTeamId,
                t.AssignedTeam != null ? t.AssignedTeam.Name : null,
                t.Subject,
                t.Description,
                t.Status,
                t.Priority,
                t.FirstResponseDeadline,
                t.ResolutionDeadline,
                t.FirstRespondedAt,
                t.ResolvedAt,
                t.CreatedAt,
                t.UpdatedAt
            ) { Version = t.Version, ResolutionSlaPausedAt = t.ResolutionSlaPausedAt })
            .FirstOrDefaultAsync(cancellationToken);

        if (ticket is null)
            throw new NotFoundException(nameof(Ticket), request.TicketId);

        return ticket;
    }
}
