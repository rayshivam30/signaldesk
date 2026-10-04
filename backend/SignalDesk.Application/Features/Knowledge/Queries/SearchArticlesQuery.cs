using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Knowledge.DTOs;

namespace SignalDesk.Application.Features.Knowledge.Queries;

// ---------------------
// Query — semantic + keyword hybrid search for RAG
// ---------------------
public record SearchArticlesQuery(
    string QueryText,
    int TopK = 3
) : IRequest<IReadOnlyList<KnowledgeArticleDto>>;

// ---------------------
// Handler
// ---------------------
public class SearchArticlesQueryHandler : IRequestHandler<SearchArticlesQuery, IReadOnlyList<KnowledgeArticleDto>>
{
    private readonly IApplicationDbContext _db;
    private readonly IEmbeddingService _embeddings;

    public SearchArticlesQueryHandler(IApplicationDbContext db, IEmbeddingService embeddings)
    {
        _db = db;
        _embeddings = embeddings;
    }

    public async Task<IReadOnlyList<KnowledgeArticleDto>> Handle(
        SearchArticlesQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.QueryText))
            return Array.Empty<KnowledgeArticleDto>();

        var topK = Math.Clamp(request.TopK, 1, 20);
        // Only search published articles in the current tenant (global filter applies).
        var published = await _db.KnowledgeArticles
            .AsNoTracking()
            .Where(a => a.Status == "Published")
            .ToListAsync(cancellationToken);

        if (published.Count == 0)
            return Array.Empty<KnowledgeArticleDto>();

        // Try semantic (vector cosine) search first
        float[]? queryVector = null;
        try
        {
            queryVector = await _embeddings.EmbedAsync(request.QueryText, cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Graceful degradation — fall through to keyword search
        }

        IEnumerable<Domain.Entities.KnowledgeArticle> ranked;

        if (queryVector is not null)
        {
            // Rank by cosine similarity against stored embeddings
            var chunks = await _db.KnowledgeArticleChunks.AsNoTracking()
                .Where(c => c.EmbeddingVector != null && published.Select(a => a.Id).Contains(c.KnowledgeArticleId))
                .ToListAsync(cancellationToken);
            var scores = chunks.Where(c => c.EmbeddingVector is { } vector && vector.Length == queryVector.Length)
                .GroupBy(c => c.KnowledgeArticleId)
                .ToDictionary(g => g.Key, g => g.Max(c => CosineSimilarity(queryVector, c.EmbeddingVector!)));
            ranked = published
                .Select(a =>
                {
                    var terms = request.QueryText.ToLower().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    var haystack = $"{a.Title} {a.Content}".ToLower();
                    var keywordHits = terms.Count(term => haystack.Contains(term));
                    var semanticScore = scores.TryGetValue(a.Id, out var score) ? score : 0f;
                    return (article: a, score: semanticScore + (keywordHits > 0 ? 0.15f + keywordHits * 0.01f : 0f));
                })
                .OrderByDescending(x => x.score)
                .Select(x => x.article);
        }
        else
        {
            ranked = KeywordRank(published, request.QueryText);
        }

        return ranked
            .Take(topK)
            .Select(a => new KnowledgeArticleDto(
                a.Id, a.OrganizationId, a.Title, a.Category, a.Content,
                a.Status, a.Version, a.PublishedAt, a.CreatedAt, a.UpdatedAt))
            .ToList();
    }

    private static IEnumerable<Domain.Entities.KnowledgeArticle> KeywordRank(
        IEnumerable<Domain.Entities.KnowledgeArticle> articles,
        string query)
    {
        var terms = query.ToLower().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return articles
            .Select(a =>
            {
                var haystack = $"{a.Title} {a.Content}".ToLower();
                var hits = terms.Count(t => haystack.Contains(t));
                return (article: a, hits);
            })
            .OrderByDescending(x => x.hits)
            .Select(x => x.article);
    }

    private static float CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length != b.Length) return 0f;
        float dot = 0f, normA = 0f, normB = 0f;
        for (int i = 0; i < a.Length; i++)
        {
            dot   += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }
        var denom = MathF.Sqrt(normA) * MathF.Sqrt(normB);
        return denom == 0f ? 0f : dot / denom;
    }
}
