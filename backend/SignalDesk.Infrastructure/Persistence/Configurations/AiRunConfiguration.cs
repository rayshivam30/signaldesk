using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence.Configurations;

public class AiRunConfiguration : IEntityTypeConfiguration<AiRun>
{
    public void Configure(EntityTypeBuilder<AiRun> builder)
    {
        builder.ToTable("ai_runs");

        builder.HasKey(a => a.Id);

        builder.Property(a => a.RunType).IsRequired().HasMaxLength(50);
        builder.Property(a => a.EventId).HasMaxLength(100);
        builder.Property(a => a.ModelName).IsRequired().HasMaxLength(100);
        builder.Property(a => a.ModelVersion).IsRequired().HasMaxLength(50);
        builder.Property(a => a.PromptInputsJson).IsRequired().HasColumnType("jsonb");
        builder.Property(a => a.RawOutputJson).IsRequired().HasColumnType("jsonb");
        builder.Property(a => a.ParsedOutputJson).IsRequired().HasColumnType("jsonb");
        builder.Property(a => a.Status).IsRequired().HasMaxLength(50);
        builder.Property(a => a.ErrorMessage).HasMaxLength(2000);

        // AI runs are immutable — no UpdatedAt
        builder.Property(a => a.CreatedAt).IsRequired();

        builder.HasIndex(a => new { a.OrganizationId, a.TicketId });
        builder.HasIndex(a => new { a.OrganizationId, a.EventId }).IsUnique()
            .HasFilter("\"EventId\" IS NOT NULL");
        builder.HasIndex(a => new { a.OrganizationId, a.CreatedAt });

        builder.HasOne(a => a.Organization)
            .WithMany()
            .HasForeignKey(a => a.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(a => a.Ticket)
            .WithMany(t => t.AiRuns)
            .HasForeignKey(a => a.TicketId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
