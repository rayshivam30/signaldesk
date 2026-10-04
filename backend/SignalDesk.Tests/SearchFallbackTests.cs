using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure.Persistence;
using SignalDesk.Infrastructure.Search;

namespace SignalDesk.Tests;

public class SearchFallbackTests
{
    [Fact]
    public async Task OpenSearchUnavailable_UsesTenantScopedPostgresFallback()
    {
        var tenant = new TenantContext();
        var organizationId = Guid.NewGuid();
        tenant.SetTenant(organizationId);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options, tenant);
        var customer = new Customer { OrganizationId = organizationId, Name = "Casey", Email = "casey@example.test" };
        db.Customers.Add(customer);
        db.Tickets.Add(new Ticket { OrganizationId = organizationId, Customer = customer, Subject = "Password reset", Description = "Cannot sign in", Status = TicketStatus.Open });
        await db.SaveChangesAsync();
        var otherOrganizationId = Guid.NewGuid();
        tenant.SetTenant(otherOrganizationId);
        var otherCustomer = new Customer { OrganizationId = otherOrganizationId, Name = "Other", Email = "other@example.test" };
        db.Customers.Add(otherCustomer);
        db.Tickets.Add(new Ticket { OrganizationId = otherOrganizationId, Customer = otherCustomer, Subject = "Password reset for another tenant", Description = "Other tenant data", Status = TicketStatus.Open });
        await db.SaveChangesAsync();
        tenant.SetTenant(organizationId);

        var service = new OpenSearchTicketSearchService(
            new FailingHttpClientFactory(), db, NullLogger<OpenSearchTicketSearchService>.Instance);
        var result = await service.SearchAsync(organizationId, "password", 1, 20, new TicketSearchFilters(null, null, null));

        Assert.Equal(1, result.Pagination.TotalCount);
        Assert.Equal("Password reset", Assert.Single(result.Data).Subject);
    }

    private sealed class FailingHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new UnavailableHandler()) { BaseAddress = new Uri("http://search.invalid") };
    }

    private sealed class UnavailableHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    }
}
