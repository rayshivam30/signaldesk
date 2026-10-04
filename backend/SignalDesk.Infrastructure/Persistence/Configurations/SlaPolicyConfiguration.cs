using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence.Configurations;

public sealed class SlaPolicyConfiguration : IEntityTypeConfiguration<SlaPolicy>
{
    public void Configure(EntityTypeBuilder<SlaPolicy> builder)
    {
        builder.ToTable("sla_policies");
        builder.HasKey(policy => policy.Id);
        builder.Property(policy => policy.CustomerTier).IsRequired().HasMaxLength(50);
        builder.Property(policy => policy.Priority).HasConversion<string>().HasMaxLength(50);
        builder.HasIndex(policy => new { policy.OrganizationId, policy.CustomerTier, policy.Priority }).IsUnique();
        builder.HasOne(policy => policy.Organization)
            .WithMany(organization => organization.SlaPolicies)
            .HasForeignKey(policy => policy.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
