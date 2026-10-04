using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Knowledge.Commands;
using SignalDesk.Application.Features.Knowledge.DTOs;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Features.Knowledge.Queries;

// ---------------------
// Query
// ---------------------
public record GetArticleByIdQuery(Guid ArticleId, bool PublishedOnly = false) : IRequest<KnowledgeArticleDto>;

// ---------------------
// Handler
// ---------------------
public class GetArticleByIdQueryHandler : IRequestHandler<GetArticleByIdQuery, KnowledgeArticleDto>
{
    private readonly IApplicationDbContext _db;

    public GetArticleByIdQueryHandler(IApplicationDbContext db) => _db = db;

    public async Task<KnowledgeArticleDto> Handle(GetArticleByIdQuery request, CancellationToken cancellationToken)
    {
        var article = await _db.KnowledgeArticles.FirstOrDefaultAsync(
            candidate => candidate.Id == request.ArticleId &&
                         (!request.PublishedOnly || candidate.Status == "Published"),
            cancellationToken)
            ?? throw new NotFoundException(nameof(KnowledgeArticle), request.ArticleId);

        return CreateArticleCommandHandler.ToDto(article);
    }
}
