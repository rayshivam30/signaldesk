using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence.Configurations;

public sealed class UserNotificationConfiguration : IEntityTypeConfiguration<UserNotification>
{
    public void Configure(EntityTypeBuilder<UserNotification> builder)
    {
        builder.ToTable("notifications");
        builder.HasKey(notification => notification.Id);
        builder.Property(notification => notification.EventType).IsRequired().HasMaxLength(100);
        builder.Property(notification => notification.Title).IsRequired().HasMaxLength(200);
        builder.Property(notification => notification.Message).IsRequired().HasMaxLength(1000);
        builder.Property(notification => notification.IdempotencyKey).IsRequired().HasMaxLength(200);
        builder.HasIndex(notification => new { notification.OrganizationId, notification.IdempotencyKey }).IsUnique();
        builder.HasIndex(notification => new { notification.OrganizationId, notification.CreatedAt });
        builder.HasOne<Ticket>()
            .WithMany()
            .HasForeignKey(notification => notification.TicketId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
