using MediatR;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Knowledge.DTOs;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Features.Knowledge.Commands;

// ---------------------
// Command
// ---------------------
public record PublishArticleCommand(Guid ArticleId, Guid PublishedByUserId) : IRequest<KnowledgeArticleDto>;

// ---------------------
// Handler
// ---------------------
public class PublishArticleCommandHandler : IRequestHandler<PublishArticleCommand, KnowledgeArticleDto>
{
    private readonly IApplicationDbContext _db;
    private readonly IEmbeddingService _embeddings;
    private readonly IOutboxService _outbox;

    public PublishArticleCommandHandler(
        IApplicationDbContext db,
        IEmbeddingService embeddings,
        IOutboxService outbox)
    {
        _db = db;
        _embeddings = embeddings;
        _outbox = outbox;
    }

    public async Task<KnowledgeArticleDto> Handle(PublishArticleCommand request, CancellationToken cancellationToken)
    {
        var article = await _db.KnowledgeArticles.FindAsync([request.ArticleId], cancellationToken)
            ?? throw new NotFoundException(nameof(KnowledgeArticle), request.ArticleId);

        if (article.Status == "Archived")
            throw new ConflictException("Archived articles cannot be published.");

        // Generate embedding from title + content for RAG retrieval
        try
        {
            var textToEmbed = $"{article.Title}\n\n{article.Content}";
            article.EmbeddingVector = await _embeddings.EmbedAsync(textToEmbed, cancellationToken);
        }
        catch (Exception)
        {
            // Graceful degradation: publish succeeds even if embedding fails.
            // The article will be retrievable via keyword search but not semantic search.
            article.EmbeddingVector = null;
        }

        article.Status = "Published";
        article.PublishedAt = DateTimeOffset.UtcNow;
        article.PublishedByUserId = request.PublishedByUserId;

        // Enqueue domain event for downstream consumers (OpenSearch indexing, etc.)
        _outbox.Enqueue(
            eventType: "KnowledgeArticlePublished",
            aggregateType: "KnowledgeArticle",
            aggregateId: article.Id.ToString(),
            organizationId: article.OrganizationId,
            payload: new
            {
                articleId   = article.Id,
                version     = article.Version,
                title       = article.Title,
                category    = article.Category,
                publishedAt = article.PublishedAt
            });

        await _db.SaveChangesAsync(cancellationToken);

        return CreateArticleCommandHandler.ToDto(article);
    }
}
