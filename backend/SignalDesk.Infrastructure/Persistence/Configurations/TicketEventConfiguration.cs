using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence.Configurations;

public class TicketEventConfiguration : IEntityTypeConfiguration<TicketEvent>
{
    public void Configure(EntityTypeBuilder<TicketEvent> builder)
    {
        builder.ToTable("ticket_events");

        builder.HasKey(e => e.Id);
        builder.Property(e => e.EventType).IsRequired().HasMaxLength(150);
        builder.Property(e => e.PayloadJson).IsRequired().HasColumnType("jsonb");

        builder.HasIndex(e => new { e.TicketId, e.CreatedAt });

        builder.HasOne(e => e.Ticket)
            .WithMany(t => t.Events)
            .HasForeignKey(e => e.TicketId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
