using Microsoft.EntityFrameworkCore;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<Organization> Organizations { get; }
    DbSet<User> Users { get; }
    DbSet<Team> Teams { get; }
    DbSet<Customer> Customers { get; }
    DbSet<Ticket> Tickets { get; }
    DbSet<TicketMessage> TicketMessages { get; }
    DbSet<TicketEvent> TicketEvents { get; }
    DbSet<AiRun> AiRuns { get; }
    DbSet<KnowledgeArticle> KnowledgeArticles { get; }
    DbSet<KnowledgeArticleChunk> KnowledgeArticleChunks { get; }
    DbSet<SlaPolicy> SlaPolicies { get; }
    DbSet<UserNotification> Notifications { get; }
    DbSet<OutboxMessage> OutboxMessages { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<TicketAttachment> TicketAttachments { get; }
    DbSet<AccountActionToken> AccountActionTokens { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
