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
    public DbSet<AiRun> AiRuns => Set<AiRun>();
    public DbSet<KnowledgeArticle> KnowledgeArticles => Set<KnowledgeArticle>();
    public DbSet<KnowledgeArticleChunk> KnowledgeArticleChunks => Set<KnowledgeArticleChunk>();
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
                
                var tenantIdExpr = Expression.Property(
                    Expression.Constant(this),
                    nameof(CurrentTenantId));

                var scopedOrganizationId = Expression.Convert(property, typeof(Guid?));
                var filter = Expression.Equal(scopedOrganizationId, tenantIdExpr);

                var lambda = Expression.Lambda(filter, parameter);
                modelBuilder.Entity(entityType.ClrType).HasQueryFilter(lambda);
            }
        }
    }

    public Guid? CurrentTenantId => _tenantContext.OrganizationId;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PrepareChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        PrepareChanges();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Persist outbox message status updates made by the background publisher.
    /// Bypasses the per-request tenant write guard because this is a system-level
    /// operation — no user session or tenant context exists in the background worker.
    /// Only <see cref="OutboxMessage"/> entity changes are expected here.
    /// </summary>
    public Task<int> SaveOutboxChangesAsync(CancellationToken cancellationToken = default)
        => base.SaveChangesAsync(acceptAllChangesOnSuccess: true, cancellationToken);

    private void PrepareChanges()
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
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

        foreach (var entry in ChangeTracker.Entries<ITenantScoped>())
        {
            if (entry.Entity is AuditLog && entry.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Audit log entries are append-only.");

            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            {
                if (!_tenantContext.OrganizationId.HasValue)
                    throw new InvalidOperationException("A tenant context is required to write tenant-scoped data.");

                if (entry.State == EntityState.Added && entry.Entity.OrganizationId == Guid.Empty)
                    entry.Entity.OrganizationId = _tenantContext.OrganizationId.Value;

                if (entry.Entity.OrganizationId != _tenantContext.OrganizationId.Value)
                    throw new InvalidOperationException("Tenant-scoped data cannot be written for another organization.");
            }
        }
    }
}
