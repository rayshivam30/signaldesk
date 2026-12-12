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
    Guid? AssignedAgentId = null,
    string? View = null, Guid? TeamId = null, DateTimeOffset? Since = null, string? Search = null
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

        if (request.TeamId.HasValue) query = query.Where(t => t.AssignedTeamId == request.TeamId);
        if (request.Since.HasValue) query = query.Where(t => t.CreatedAt >= request.Since);
        if (request.View is "unassigned" or "risk")
            query = query.Where(t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed);
        if (request.View == "unassigned") query = query.Where(t => t.AssignedAgentId == null);
        if (request.View == "risk")
        {
            var cutoff = DateTimeOffset.UtcNow.AddMinutes(30);
            query = query.Where(t => (t.FirstRespondedAt == null && t.FirstResponseDeadline <= cutoff)
                || (t.ResolutionSlaPausedAt == null && t.ResolutionDeadline <= cutoff));
        }
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLowerInvariant();
            long.TryParse(term.TrimStart('#'), out var number);
            query = query.Where(t => t.TicketNumber == number || t.Subject.ToLower().Contains(term)
                || t.Description.ToLower().Contains(term) || t.Customer!.Email.ToLower().Contains(term)
                || t.Customer.Name.ToLower().Contains(term) || t.Messages.Any(m => m.Body.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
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
            ) { Version = t.Version, ResolutionSlaPausedAt = t.ResolutionSlaPausedAt })
            .ToListAsync(cancellationToken);

        return PagedResult<TicketDto>.Create(items, page, pageSize, totalCount);
    }
}
