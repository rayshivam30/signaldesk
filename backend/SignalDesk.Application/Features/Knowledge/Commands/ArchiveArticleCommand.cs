using MediatR;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Knowledge.DTOs;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Features.Knowledge.Commands;

// ---------------------
// Command
// ---------------------
public record ArchiveArticleCommand(Guid ArticleId) : IRequest<KnowledgeArticleDto>;

// ---------------------
// Handler
// ---------------------
public class ArchiveArticleCommandHandler : IRequestHandler<ArchiveArticleCommand, KnowledgeArticleDto>
{
    private readonly IApplicationDbContext _db;

    public ArchiveArticleCommandHandler(IApplicationDbContext db) => _db = db;

    public async Task<KnowledgeArticleDto> Handle(ArchiveArticleCommand request, CancellationToken cancellationToken)
    {
        var article = await _db.KnowledgeArticles.FindAsync([request.ArticleId], cancellationToken)
            ?? throw new NotFoundException(nameof(KnowledgeArticle), request.ArticleId);

        if (article.Status == "Archived")
            throw new ConflictException("Article is already archived.");

        article.Status = "Archived";

        await _db.SaveChangesAsync(cancellationToken);

        return CreateArticleCommandHandler.ToDto(article);
    }
}
