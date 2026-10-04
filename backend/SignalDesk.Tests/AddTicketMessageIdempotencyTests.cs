using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Features.Tickets.Commands;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Tests;

public sealed class AddTicketMessageIdempotencyTests
{
    [Fact]
    public async Task RepeatedMessageWithKey_ReturnsOriginalMessage()
    {
        var (db, ticket) = await CreateAsync();
        var handler = new AddTicketMessageCommandHandler(db);
        var command = new AddTicketMessageCommand(ticket.Id, null, "Customer", MessageType.CustomerMessage, true, "Need an update", "inbound:mail-1");

        var first = await handler.Handle(command, CancellationToken.None);
        var retry = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(first.Id, retry.Id);
        Assert.Single(await db.TicketMessages.IgnoreQueryFilters().ToListAsync());
    }

    [Fact]
    public async Task ReusingMessageKeyWithDifferentBody_ReturnsConflict()
    {
        var (db, ticket) = await CreateAsync();
        var handler = new AddTicketMessageCommandHandler(db);
        await handler.Handle(new AddTicketMessageCommand(ticket.Id, null, "Customer", MessageType.CustomerMessage, true, "First body", "inbound:mail-2"), CancellationToken.None);

        await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(
            new AddTicketMessageCommand(ticket.Id, null, "Customer", MessageType.CustomerMessage, true, "Different body", "inbound:mail-2"),
            CancellationToken.None));
    }

    private static async Task<(ApplicationDbContext Db, Ticket Ticket)> CreateAsync()
    {
        var tenant = new TenantContext();
        var organizationId = Guid.NewGuid();
        tenant.SetTenant(organizationId);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new ApplicationDbContext(options, tenant);
        var customer = new Customer { OrganizationId = organizationId, Name = "Customer", Email = "customer@example.test" };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        var ticket = new Ticket
        {
            OrganizationId = organizationId,
            CustomerId = customer.Id,
            Customer = customer,
            Subject = "Help",
            Description = "Need help",
            Status = TicketStatus.Open,
            Priority = TicketPriority.Medium
        };
        db.Tickets.Add(ticket);
        await db.SaveChangesAsync();
        return (db, ticket);
    }
}
