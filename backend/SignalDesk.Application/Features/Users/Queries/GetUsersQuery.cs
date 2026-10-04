using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Users.DTOs;

namespace SignalDesk.Application.Features.Users.Queries;

// ---------------------
// Query Definition
// ---------------------
public record GetUsersQuery : IRequest<IReadOnlyList<UserDto>>;

// ---------------------
// Handler
// ---------------------
public class GetUsersQueryHandler : IRequestHandler<GetUsersQuery, IReadOnlyList<UserDto>>
{
    private readonly IApplicationDbContext _db;

    public GetUsersQueryHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<UserDto>> Handle(GetUsersQuery request, CancellationToken cancellationToken)
    {
        return await _db.Users
            .AsNoTracking()
            .OrderBy(u => u.FullName)
            .Select(u => new UserDto(
                u.Id,
                u.OrganizationId,
                u.Email,
                u.FullName,
                u.Role,
                u.Status,
                u.TeamId,
                u.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}
