using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Common;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence;

public class ApplicationDbContext : DbContext, IApplicationDbContext
{
    private readonly ITenantContext _tenantContext;

    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options,
        ITenantContext tenantContext)
        : base(options)
    {
        _tenantContext = tenantContext;
    }

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketMessage> TicketMessages => Set<TicketMessage>();
    public DbSet<TicketEvent> TicketEvents => Set<TicketEvent>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        // Apply Global Multi-Tenant Query Filter
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(ITenantScoped).IsAssignableFrom(entityType.ClrType))
            {
                var parameter = Expression.Parameter(entityType.ClrType, "e");
                var property = Expression.Property(parameter, nameof(ITenantScoped.OrganizationId));
                
                // e => !_tenantContext.OrganizationId.HasValue || e.OrganizationId == _tenantContext.OrganizationId.Value
                var tenantIdExpr = Expression.Property(
                    Expression.Constant(this),
                    nameof(CurrentTenantId));

                var hasValueExpr = Expression.Property(tenantIdExpr, nameof(Nullable<Guid>.HasValue));
                var valueExpr = Expression.Property(tenantIdExpr, nameof(Nullable<Guid>.Value));

                var notHasValue = Expression.Not(hasValueExpr);
                var equalsTenant = Expression.Equal(property, valueExpr);
                var filter = Expression.OrElse(notHasValue, equalsTenant);

                var lambda = Expression.Lambda(filter, parameter);
                modelBuilder.Entity(entityType.ClrType).HasQueryFilter(lambda);
            }
        }
    }

    public Guid? CurrentTenantId => _tenantContext.OrganizationId;

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var entries = ChangeTracker.Entries<AuditableEntity>();
        var now = DateTimeOffset.UtcNow;

        foreach (var entry in entries)
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }

        // Auto-assign Tenant ID for new ITenantScoped entities if not explicitly specified
        if (_tenantContext.OrganizationId.HasValue)
        {
            var tenantEntries = ChangeTracker.Entries<ITenantScoped>()
                .Where(e => e.State == EntityState.Added && e.Entity.OrganizationId == Guid.Empty);

            foreach (var entry in tenantEntries)
            {
                entry.Entity.OrganizationId = _tenantContext.OrganizationId.Value;
            }
        }

        return await base.SaveChangesAsync(cancellationToken);
    }
}
