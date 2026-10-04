using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Tickets.Commands;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Tests;

public class CreateTicketIdempotencyTests
{
    [Fact]
    public async Task RepeatedSameRequestWithKey_ReturnsOriginalTicket()
    {
        var (db, handler, customer) = await CreateAsync();
        var command = new CreateTicketCommand(customer.Id, "Help", "Cannot sign in", TicketPriority.Medium, "retry-1");

        var first = await handler.Handle(command, CancellationToken.None);
        var retry = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(first.Id, retry.Id);
        Assert.Single(await db.Tickets.IgnoreQueryFilters().ToListAsync());
        Assert.Single(await db.TicketEvents.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task ReusingKeyWithDifferentPayload_ReturnsConflict()
    {
        var (_, handler, customer) = await CreateAsync();
        await handler.Handle(new CreateTicketCommand(customer.Id, "First", "Body", TicketPriority.Low, "retry-2"), CancellationToken.None);

        await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(
            new CreateTicketCommand(customer.Id, "Different", "Body", TicketPriority.Low, "retry-2"), CancellationToken.None));
    }

    private static async Task<(ApplicationDbContext Db, CreateTicketCommandHandler Handler, Customer Customer)> CreateAsync()
    {
        var tenant = new TenantContext();
        var orgId = Guid.NewGuid();
        tenant.SetTenant(orgId);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new ApplicationDbContext(options, tenant);
        var customer = new Customer { OrganizationId = orgId, Name = "Customer", Email = "customer@example.test" };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return (db, new CreateTicketCommandHandler(db, new NoopOutbox(), new FixedSla()), customer);
    }

    private sealed class NoopOutbox : IOutboxService
    {
        public void Enqueue(string eventType, string aggregateType, string aggregateId, Guid organizationId, object payload) { }
    }

    private sealed class FixedSla : ISlaPolicyService
    {
        public Task<(DateTimeOffset FirstResponseDeadline, DateTimeOffset ResolutionDeadline)> GetDeadlinesAsync(Guid organizationId, TicketPriority priority, string customerTier, DateTimeOffset createdAt, CancellationToken cancellationToken = default)
            => Task.FromResult((createdAt.AddHours(1), createdAt.AddHours(8)));
        public Task<IReadOnlyList<SlaPolicyDto>> GetPoliciesAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task SavePolicyAsync(SlaPolicyDto policy, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }
}
