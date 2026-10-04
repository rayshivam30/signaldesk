using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence.Configurations;

public sealed class KnowledgeArticleChunkConfiguration : IEntityTypeConfiguration<KnowledgeArticleChunk>
{
    public void Configure(EntityTypeBuilder<KnowledgeArticleChunk> builder)
    {
        builder.ToTable("knowledge_article_chunks");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Content).IsRequired();
        builder.Property(x => x.EmbeddingVector).HasColumnType("real[]");
        builder.HasIndex(x => new { x.OrganizationId, x.KnowledgeArticleId, x.ArticleVersion, x.ChunkIndex }).IsUnique();
        builder.HasOne(x => x.Article).WithMany(x => x.Chunks).HasForeignKey(x => x.KnowledgeArticleId).OnDelete(DeleteBehavior.Cascade);
    }
}
