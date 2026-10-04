using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Customers.DTOs;

namespace SignalDesk.Application.Features.Customers.Queries;

// ---------------------
// Query Definition
// ---------------------
public record GetCustomersQuery(
    int Page = 1,
    int PageSize = 20,
    string? SearchEmail = null
) : IRequest<PagedResult<CustomerDto>>;

// ---------------------
// Handler
// ---------------------
public class GetCustomersQueryHandler : IRequestHandler<GetCustomersQuery, PagedResult<CustomerDto>>
{
    private readonly IApplicationDbContext _db;

    public GetCustomersQueryHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<PagedResult<CustomerDto>> Handle(GetCustomersQuery request, CancellationToken cancellationToken)
    {
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var page = Math.Max(request.Page, 1);

        var query = _db.Customers.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(request.SearchEmail))
        {
            var emailLower = request.SearchEmail.Trim().ToLowerInvariant();
            query = query.Where(c => c.Email.Contains(emailLower));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(c => c.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new CustomerDto(
                c.Id,
                c.OrganizationId,
                c.Email,
                c.Name,
                c.Company,
                c.Tier,
                c.CreatedAt))
            .ToListAsync(cancellationToken);

        return PagedResult<CustomerDto>.Create(items, page, pageSize, totalCount);
    }
}
