using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Teams.DTOs;

namespace SignalDesk.Application.Features.Teams.Queries;

// ---------------------
// Query Definition
// ---------------------
public record GetTeamsQuery : IRequest<IReadOnlyList<TeamDto>>;

// ---------------------
// Handler
// ---------------------
public class GetTeamsQueryHandler : IRequestHandler<GetTeamsQuery, IReadOnlyList<TeamDto>>
{
    private readonly IApplicationDbContext _db;

    public GetTeamsQueryHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<TeamDto>> Handle(GetTeamsQuery request, CancellationToken cancellationToken)
    {
        return await _db.Teams
            .AsNoTracking()
            .OrderBy(t => t.Name)
            .Select(t => new TeamDto(t.Id, t.OrganizationId, t.Name, t.Description, t.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}
