using SignalDesk.Domain.Common;

namespace SignalDesk.Domain.Entities;

/// <summary>A versioned text segment prepared for semantic retrieval.</summary>
public class KnowledgeArticleChunk : BaseEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Guid KnowledgeArticleId { get; set; }
    public KnowledgeArticle? Article { get; set; }
    public int ArticleVersion { get; set; }
    public int ChunkIndex { get; set; }
    public string Content { get; set; } = string.Empty;
    public float[]? EmbeddingVector { get; set; }
}
