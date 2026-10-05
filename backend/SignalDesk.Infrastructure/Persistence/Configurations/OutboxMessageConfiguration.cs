using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence.Configurations;

public class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");

        builder.HasKey(o => o.Id);
        builder.Property(o => o.EventType).IsRequired().HasMaxLength(150);
        builder.Property(o => o.AggregateType).IsRequired().HasMaxLength(100);
        builder.Property(o => o.AggregateId).IsRequired().HasMaxLength(100);
        builder.Property(o => o.CorrelationId).HasMaxLength(100);
        builder.Property(o => o.PayloadJson).IsRequired().HasColumnType("jsonb");
        builder.Property(o => o.Status).IsRequired().HasMaxLength(50);

        builder.HasIndex(o => new { o.Status, o.CreatedAt });
        builder.HasIndex(o => new { o.Status, o.LeaseExpiresAt, o.CreatedAt });
    }
}
