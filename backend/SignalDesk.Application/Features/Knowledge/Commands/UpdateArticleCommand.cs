using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Knowledge.DTOs;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Features.Knowledge.Commands;

// ---------------------
// Command
// ---------------------
public record UpdateArticleCommand(
    Guid ArticleId,
    string Title,
    string Category,
    string Content
) : IRequest<KnowledgeArticleDto>;

// ---------------------
// Validator
// ---------------------
public class UpdateArticleCommandValidator : AbstractValidator<UpdateArticleCommand>
{
    public UpdateArticleCommandValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Category).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Content).NotEmpty().MaximumLength(CreateArticleCommandValidator.MaximumContentLength);
    }
}

// ---------------------
// Handler
// ---------------------
public class UpdateArticleCommandHandler : IRequestHandler<UpdateArticleCommand, KnowledgeArticleDto>
{
    private readonly IApplicationDbContext _db;
    private readonly IOutboxService? _outbox;

    public UpdateArticleCommandHandler(IApplicationDbContext db, IOutboxService? outbox = null)
    { _db = db; _outbox = outbox; }

    public async Task<KnowledgeArticleDto> Handle(UpdateArticleCommand request, CancellationToken cancellationToken)
    {
        var article = await _db.KnowledgeArticles.FindAsync([request.ArticleId], cancellationToken)
            ?? throw new NotFoundException(nameof(KnowledgeArticle), request.ArticleId);

        if (article.Status == "Archived")
            throw new ConflictException("Archived articles cannot be edited.");

        article.Title    = request.Title.Trim();
        article.Category = request.Category.Trim();
        article.Content  = request.Content.Trim();
        article.Version += 1;
        // Clear stale embedding — re-embedded on next publish
        article.EmbeddingVector = null;

        var existingChunks = await _db.KnowledgeArticleChunks
            .Where(c => c.KnowledgeArticleId == article.Id)
            .ToListAsync(cancellationToken);
        _db.KnowledgeArticleChunks.RemoveRange(existingChunks);

        if (article.Status == "Published")
        {
            _outbox?.Enqueue(
                eventType: "KnowledgeArticlePublished",
                aggregateType: "KnowledgeArticle",
                aggregateId: article.Id.ToString(),
                organizationId: article.OrganizationId,
                payload: new { articleId = article.Id, version = article.Version, title = article.Title, category = article.Category, publishedAt = article.PublishedAt });
        }

        await _db.SaveChangesAsync(cancellationToken);

        return CreateArticleCommandHandler.ToDto(article);
    }
}
