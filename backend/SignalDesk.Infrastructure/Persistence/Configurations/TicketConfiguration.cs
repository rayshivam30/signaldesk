using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence.Configurations;

public class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("tickets");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.TicketNumber)
            .ValueGeneratedOnAdd();

        builder.Property(t => t.Subject).IsRequired().HasMaxLength(300);
        builder.Property(t => t.Description).IsRequired();
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(50);
        builder.Property(t => t.Priority).HasConversion<string>().HasMaxLength(50);
        builder.Property(t => t.IdempotencyKey).HasMaxLength(200);
        builder.Property(t => t.IdempotencyRequestHash).HasMaxLength(64);

        builder.Property(t => t.Version).IsRowVersion();

        builder.HasIndex(t => new { t.OrganizationId, t.TicketNumber }).IsUnique();
        builder.HasIndex(t => new { t.OrganizationId, t.Status, t.Priority });
        builder.HasIndex(t => new { t.OrganizationId, t.AssignedAgentId });
        builder.HasIndex(t => new { t.OrganizationId, t.ParentTicketId });
        builder.HasIndex(t => new { t.OrganizationId, t.IdempotencyKey }).IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL");

        builder.HasOne(t => t.Organization)
            .WithMany(o => o.Tickets)
            .HasForeignKey(t => t.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(t => t.Customer)
            .WithMany(c => c.Tickets)
            .HasForeignKey(t => t.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(t => t.AssignedAgent)
            .WithMany(u => u.AssignedTickets)
            .HasForeignKey(t => t.AssignedAgentId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(t => t.AssignedTeam)
            .WithMany(team => team.AssignedTickets)
            .HasForeignKey(t => t.AssignedTeamId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(t => t.ParentTicket)
            .WithMany(t => t.FollowUpTickets)
            .HasForeignKey(t => t.ParentTicketId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
