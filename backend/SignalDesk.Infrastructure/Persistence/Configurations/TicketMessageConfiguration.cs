using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence.Configurations;

public class TicketMessageConfiguration : IEntityTypeConfiguration<TicketMessage>
{
    public void Configure(EntityTypeBuilder<TicketMessage> builder)
    {
        builder.ToTable("ticket_messages");

        builder.HasKey(m => m.Id);
        builder.Property(m => m.SenderType).IsRequired().HasMaxLength(50);
        builder.Property(m => m.MessageType).HasConversion<string>().HasMaxLength(50);
        builder.Property(m => m.Body).IsRequired();
        builder.Property(m => m.IdempotencyKey).HasMaxLength(200);
        builder.Property(m => m.IdempotencyRequestHash).HasMaxLength(64);

        builder.HasIndex(m => new { m.TicketId, m.CreatedAt });
        builder.HasIndex(m => new { m.OrganizationId, m.TicketId, m.IdempotencyKey })
            .IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL");

        builder.HasOne(m => m.Ticket)
            .WithMany(t => t.Messages)
            .HasForeignKey(m => m.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(m => m.SenderUser)
            .WithMany()
            .HasForeignKey(m => m.SenderUserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
