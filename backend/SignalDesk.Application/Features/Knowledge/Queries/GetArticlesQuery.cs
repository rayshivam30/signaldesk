using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Knowledge.DTOs;

namespace SignalDesk.Application.Features.Knowledge.Queries;

// ---------------------
// Query
// ---------------------
public record GetArticlesQuery(
    int Page = 1,
    int PageSize = 20,
    string? Status = null,
    string? Category = null,
    string? Search = null,
    bool PublishedOnly = false
) : IRequest<PagedResult<KnowledgeArticleDto>>;

// ---------------------
// Handler
// ---------------------
public class GetArticlesQueryHandler : IRequestHandler<GetArticlesQuery, PagedResult<KnowledgeArticleDto>>
{
    private readonly IApplicationDbContext _db;

    public GetArticlesQueryHandler(IApplicationDbContext db) => _db = db;

    public async Task<PagedResult<KnowledgeArticleDto>> Handle(GetArticlesQuery request, CancellationToken cancellationToken)
    {
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var page     = Math.Max(request.Page, 1);

        var query = _db.KnowledgeArticles.AsNoTracking().AsQueryable();

        if (request.PublishedOnly)
            query = query.Where(article => article.Status == "Published");

        if (!string.IsNullOrWhiteSpace(request.Status))
            query = query.Where(a => a.Status == request.Status);

        if (!string.IsNullOrWhiteSpace(request.Category))
            query = query.Where(a => a.Category == request.Category);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(a =>
                a.Title.ToLower().Contains(term) ||
                a.Content.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(a => a.UpdatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new KnowledgeArticleDto(
                a.Id, a.OrganizationId, a.Title, a.Category, a.Content,
                a.Status, a.Version, a.PublishedAt, a.CreatedAt, a.UpdatedAt))
            .ToListAsync(cancellationToken);

        return PagedResult<KnowledgeArticleDto>.Create(items, page, pageSize, totalCount);
    }
}
