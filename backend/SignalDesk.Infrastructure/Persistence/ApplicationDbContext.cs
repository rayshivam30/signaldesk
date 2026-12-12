using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Common;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Infrastructure.Persistence;

public class ApplicationDbContext : DbContext, IApplicationDbContext
{
    private readonly ITenantContext _tenantContext;
    private readonly ITicketRealtimePublisher? _realtimePublisher;

    public ApplicationDbContext(
        DbContextOptions<ApplicationDbContext> options,
        ITenantContext tenantContext,
        ITicketRealtimePublisher? realtimePublisher = null)
        : base(options)
    {
        _tenantContext = tenantContext;
        _realtimePublisher = realtimePublisher;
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
    public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();
    public DbSet<UserNotification> Notifications => Set<UserNotification>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<TicketAttachment> TicketAttachments => Set<TicketAttachment>();
    public DbSet<AccountActionToken> AccountActionTokens => Set<AccountActionToken>();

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
        var changes = GetTicketChanges();
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        if (_realtimePublisher is not null && changes.Count > 0)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await PublishTicketChangesAsync(changes, CancellationToken.None);
                }
                catch
                {
                    // Best effort in sync fallback; async SaveChangesAsync is the primary path
                }
            });
        }
        return result;
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        PrepareChanges();
        var changes = GetTicketChanges();
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        await PublishTicketChangesAsync(changes, cancellationToken);
        return result;
    }

    private IReadOnlyList<(Guid OrganizationId, Guid TicketId, string ChangeType)> GetTicketChanges()
    {
        var changes = new List<(Guid, Guid, string)>();
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (entry.Entity is Ticket ticket)
                changes.Add((ticket.OrganizationId, ticket.Id, entry.State == EntityState.Added ? "created" : "updated"));
            else if (entry.Entity is TicketMessage message)
                changes.Add((message.OrganizationId, message.TicketId, "message"));
            else if (entry.Entity is TicketEvent ticketEvent)
                changes.Add((ticketEvent.OrganizationId, ticketEvent.TicketId, "event"));
        }
        return changes.GroupBy(change => (change.Item1, change.Item2))
            .Select(group =>
            {
                var changeType = group.Any(change => change.Item3 == "message") ? "message"
                    : group.Any(change => change.Item3 == "created") ? "created" : "updated";
                return (OrganizationId: group.Key.Item1, TicketId: group.Key.Item2, ChangeType: changeType);
            })
            .ToArray();
    }

    private async Task PublishTicketChangesAsync(
        IReadOnlyList<(Guid OrganizationId, Guid TicketId, string ChangeType)> changes,
        CancellationToken cancellationToken)
    {
        if (_realtimePublisher is null) return;
        foreach (var (organizationId, ticketId, changeType) in changes)
            await _realtimePublisher.PublishChangedAsync(organizationId, ticketId, changeType, cancellationToken);
    }

    /// <summary>
    /// Persist outbox message status updates made by the background publisher.
    /// Bypasses the per-request tenant write guard because this is a system-level
    /// operation — no user session or tenant context exists in the background worker.
    /// Only <see cref="OutboxMessage"/> entity changes are expected here.
    /// </summary>
    public Task<int> SaveOutboxChangesAsync(CancellationToken cancellationToken = default)
        => base.SaveChangesAsync(acceptAllChangesOnSuccess: true, cancellationToken);

    /// <summary>
    /// Persist SLA worker events across tenants. Only append-only ticket events and outbox rows
    /// are accepted; business ticket state remains writable only within a tenant request.
    /// </summary>
    public Task<int> SaveSlaChangesAsync(CancellationToken cancellationToken = default)
    {
        var changes = ChangeTracker.Entries()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToArray();
        if (changes.Any(entry => entry.Entity is not TicketEvent and not OutboxMessage and not UserNotification &&
                                 !(entry.Entity is Ticket && entry.State == EntityState.Modified)))
            throw new InvalidOperationException("Background workers may only update ticket state or append ticket events, notifications, and outbox messages.");
        if (changes.Any(entry => entry.Entity is ITenantScoped scoped && scoped.OrganizationId == Guid.Empty))
            throw new InvalidOperationException("SLA worker records must include an organization ID.");

        return base.SaveChangesAsync(acceptAllChangesOnSuccess: true, cancellationToken);
    }

    internal bool PreserveSeedDates { get; set; }

    private void PrepareChanges()
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.State == EntityState.Added && !PreserveSeedDates)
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
