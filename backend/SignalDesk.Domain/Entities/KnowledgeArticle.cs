using SignalDesk.Domain.Common;

namespace SignalDesk.Domain.Entities;

/// <summary>
/// A knowledge base article that can be retrieved during AI triage
/// to ground response drafts in verified content.
/// </summary>
public class KnowledgeArticle : AuditableEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Organization? Organization { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string Status { get; set; } = "Draft"; // Draft | Published | Archived

    /// <summary>
    /// Monotonically increasing version counter; bumped on every content edit.
    /// </summary>
    public int Version { get; set; } = 1;

    public DateTimeOffset? PublishedAt { get; set; }
    public Guid? PublishedByUserId { get; set; }

    // Retained for compatibility with existing published rows; new semantic indexing uses versioned chunks.
    public float[]? EmbeddingVector { get; set; }

    public ICollection<KnowledgeArticleChunk> Chunks { get; set; } = new List<KnowledgeArticleChunk>();
}
