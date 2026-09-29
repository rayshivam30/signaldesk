using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Tickets.DTOs;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Application.Features.Tickets.Queries;

// ---------------------
// Query Definition
// ---------------------
public record GetTicketsQuery(
    int Page = 1,
    int PageSize = 20,
    TicketStatus? Status = null,
    TicketPriority? Priority = null,
    Guid? AssignedAgentId = null
) : IRequest<PagedResult<TicketDto>>;

// ---------------------
// Handler
// ---------------------
public class GetTicketsQueryHandler : IRequestHandler<GetTicketsQuery, PagedResult<TicketDto>>
{
    private readonly IApplicationDbContext _db;

    public GetTicketsQueryHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<PagedResult<TicketDto>> Handle(GetTicketsQuery request, CancellationToken cancellationToken)
    {
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var page = Math.Max(request.Page, 1);

        var query = _db.Tickets
            .AsNoTracking()
            .Include(t => t.Customer)
            .Include(t => t.AssignedAgent)
            .Include(t => t.AssignedTeam)
            .AsQueryable();

        if (request.Status.HasValue)
            query = query.Where(t => t.Status == request.Status.Value);

        if (request.Priority.HasValue)
            query = query.Where(t => t.Priority == request.Priority.Value);

        if (request.AssignedAgentId.HasValue)
            query = query.Where(t => t.AssignedAgentId == request.AssignedAgentId.Value);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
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
            ))
            .ToListAsync(cancellationToken);

        return PagedResult<TicketDto>.Create(items, page, pageSize, totalCount);
    }
}
