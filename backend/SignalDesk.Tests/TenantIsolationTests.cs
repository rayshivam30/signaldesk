using Microsoft.EntityFrameworkCore;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Tests;

public class TenantIsolationTests
{
    [Fact]
    public void QueryFilter_WithoutTenant_DoesNotGenerateAnUnfilteredTenantQuery()
    {
        var tenantContext = new TenantContext();
        using var db = CreateContext(tenantContext);

        var sql = db.Tickets.ToQueryString();
        Assert.Contains("WHERE FALSE", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void QueryFilter_WithTenant_RestrictsRowsToThatOrganization()
    {
        var organizationId = Guid.NewGuid();
        var tenantContext = new TenantContext();
        tenantContext.SetTenant(organizationId);
        using var db = CreateContext(tenantContext);

        var sql = db.Tickets.ToQueryString();

        Assert.Contains("\"OrganizationId\" =", sql);
        Assert.Contains(organizationId.ToString(), sql);
    }

    [Fact]
    public void QueryFilter_ProtectsMessagesAttachmentsUsersAndAccountTokens()
    {
        var organizationId = Guid.NewGuid();
        var tenantContext = new TenantContext();
        tenantContext.SetTenant(organizationId);
        using var db = CreateContext(tenantContext);

        var queries = new[]
        {
            db.TicketMessages.ToQueryString(),
            db.TicketAttachments.ToQueryString(),
            db.Users.ToQueryString(),
            db.AccountActionTokens.ToQueryString(),
            db.OutboxMessages.ToQueryString()
        };

        foreach (var sql in queries)
        {
            Assert.Contains("\"OrganizationId\" =", sql);
            Assert.Contains(organizationId.ToString(), sql);
        }
    }

    [Fact]
    public async Task SaveChangesAsync_WithoutTenant_RejectsTenantScopedWrites()
    {
        using var db = CreateContext(new TenantContext());
        db.Tickets.Add(new Ticket { Subject = "Must not write without tenant" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_WithDifferentTenant_RejectsCrossTenantWrites()
    {
        var tenantContext = new TenantContext();
        tenantContext.SetTenant(Guid.NewGuid());
        using var db = CreateContext(tenantContext);
        db.Tickets.Add(new Ticket
        {
            OrganizationId = Guid.NewGuid(),
            Subject = "Must not write into another tenant"
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsAuditLogUpdates()
    {
        var organizationId = Guid.NewGuid();
        var tenantContext = new TenantContext();
        tenantContext.SetTenant(organizationId);
        using var db = CreateContext(tenantContext);
        var audit = new AuditLog
        {
            OrganizationId = organizationId,
            Action = "LoginSucceeded",
            ResourceType = "User",
            ResourceId = Guid.NewGuid().ToString()
        };
        db.AuditLogs.Attach(audit);
        db.Entry(audit).State = EntityState.Modified;

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    private static ApplicationDbContext CreateContext(TenantContext tenantContext)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused")
            .Options;
        return new ApplicationDbContext(options, tenantContext);
    }
}
