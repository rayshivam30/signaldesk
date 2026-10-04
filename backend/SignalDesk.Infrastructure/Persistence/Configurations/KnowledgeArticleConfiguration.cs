using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence.Configurations;

public class KnowledgeArticleConfiguration : IEntityTypeConfiguration<KnowledgeArticle>
{
    public void Configure(EntityTypeBuilder<KnowledgeArticle> builder)
    {
        builder.ToTable("knowledge_articles");

        builder.HasKey(a => a.Id);

        builder.Property(a => a.Title).IsRequired().HasMaxLength(300);
        builder.Property(a => a.Category).IsRequired().HasMaxLength(100);
        builder.Property(a => a.Content).IsRequired();
        builder.Property(a => a.Status).IsRequired().HasMaxLength(50);
        builder.Property(a => a.Version).IsRequired();

        // Legacy whole-article vector retained for compatibility; new retrieval uses chunk vectors.
        builder.Property(a => a.EmbeddingVector)
            .HasColumnType("real[]")
            .IsRequired(false);

        builder.HasIndex(a => new { a.OrganizationId, a.Status });
        builder.HasIndex(a => new { a.OrganizationId, a.Category });
        builder.HasIndex(a => new { a.OrganizationId, a.UpdatedAt });

        builder.HasOne(a => a.Organization)
            .WithMany()
            .HasForeignKey(a => a.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
