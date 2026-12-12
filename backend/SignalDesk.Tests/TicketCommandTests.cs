using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Features.Tickets.Commands;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Tests;

/// <summary>
/// Unit tests for ticket state machine commands.
/// Uses EF Core in-memory SQLite to avoid a live database.
/// </summary>
public class TicketCommandTests : IDisposable
{
    // ---- In-memory DB helpers ----

    private static ApplicationDbContext CreateContext(Guid organizationId)
    {
        var tenantContext = new TenantContext();
        tenantContext.SetTenant(organizationId);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options, tenantContext);
    }

    private static (ApplicationDbContext db, Ticket ticket, Customer customer) Seed(
        Guid orgId,
        TicketStatus initialStatus = TicketStatus.Open)
    {
        var db = CreateContext(orgId);

        var customer = new Customer
        {
            OrganizationId = orgId,
            Email = "user@example.com",
            Name = "Test User",
            Company = "Acme",
            Tier = "Standard"
        };
        db.Customers.Add(customer);
        db.SaveChanges();

        var ticket = new Ticket
        {
            OrganizationId = orgId,
            CustomerId = customer.Id,
            Subject = "Test ticket",
            Description = "Some description",
            Status = initialStatus,
            Priority = TicketPriority.Medium
        };
        db.Tickets.Add(ticket);
        db.SaveChanges();

        return (db, ticket, customer);
    }

    public void Dispose() { }

    [Fact]
    public async Task CustomerReply_ReopensOnceAndRestartsSla()
    {
        var (db, ticket, _) = Seed(Guid.NewGuid(), TicketStatus.Resolved);
        ticket.ResolvedAt = DateTimeOffset.UtcNow.AddHours(-47);
        db.SaveChanges();
        var handler = new AddTicketMessageCommandHandler(db, new TestSlaPolicyService());
        var request = new AddTicketMessageCommand(ticket.Id, null, "Customer", MessageType.CustomerMessage, true, "Still broken", "retry");
        await handler.Handle(request, default);
        await handler.Handle(request, default);
        Assert.Equal(TicketStatus.InProgress, ticket.Status);
        Assert.Null(ticket.ResolvedAt);
        Assert.True(ticket.ResolutionDeadline > DateTimeOffset.UtcNow);
        Assert.Single(db.Notifications);
        Assert.Single(db.TicketMessages);
    }

    [Fact]
    public async Task Resolve_WaitingTicket_EncodesFreeText()
    {
        var (db, ticket, _) = Seed(Guid.NewGuid(), TicketStatus.WaitingForCustomer);
        const string notes = "Changed \"region\"\nRetested.";
        await new ResolveTicketCommandHandler(db).Handle(new(ticket.Id, "Update", notes), default);
        var json = System.Text.Json.JsonDocument.Parse(db.TicketEvents.Single(e => e.EventType == "TicketResolved").PayloadJson);
        Assert.Equal(notes, json.RootElement.GetProperty("notes").GetString());
    }

    // ---- StartWorkCommand ----

    [Theory]
    [InlineData(TicketStatus.Open)]
    [InlineData(TicketStatus.Assigned)]
    public async Task StartWork_FromOpenOrAssigned_TransitionsToInProgress(TicketStatus initial)
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, initial);
        var handler = new StartWorkCommandHandler(db);

        var result = await handler.Handle(new StartWorkCommand(ticket.Id), CancellationToken.None);

        Assert.Equal(TicketStatus.InProgress, result.Status);
    }

    [Theory]
    [InlineData(TicketStatus.InProgress)]
    [InlineData(TicketStatus.WaitingForCustomer)]
    [InlineData(TicketStatus.Resolved)]
    [InlineData(TicketStatus.Closed)]
    public async Task StartWork_FromInvalidStatus_ThrowsConflict(TicketStatus invalid)
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, invalid);
        var handler = new StartWorkCommandHandler(db);

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(new StartWorkCommand(ticket.Id), CancellationToken.None));
    }

    [Fact]
    public async Task StartWork_NonExistentTicket_ThrowsNotFound()
    {
        var orgId = Guid.NewGuid();
        var db = CreateContext(orgId);
        var handler = new StartWorkCommandHandler(db);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new StartWorkCommand(Guid.NewGuid()), CancellationToken.None));
    }

    [Fact]
    public async Task StartWork_AppendsStatusChangedEvent()
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, TicketStatus.Open);
        var handler = new StartWorkCommandHandler(db);

        await handler.Handle(new StartWorkCommand(ticket.Id), CancellationToken.None);

        var events = db.TicketEvents.Where(e => e.TicketId == ticket.Id).ToList();
        Assert.Contains(events, e => e.EventType == "TicketStatusChanged");
    }

    // ---- EscalateTicketCommand ----

    [Fact]
    public async Task Escalate_FromInProgress_TransitionsToEscalated()
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, TicketStatus.InProgress);
        var handler = new EscalateTicketCommandHandler(db);

        var result = await handler.Handle(
            new EscalateTicketCommand(ticket.Id, "Customer threatening churn."),
            CancellationToken.None);

        Assert.Equal(TicketStatus.Escalated, result.Status);
    }

    [Theory]
    [InlineData(TicketStatus.Open)]
    [InlineData(TicketStatus.Assigned)]
    [InlineData(TicketStatus.WaitingForCustomer)]
    [InlineData(TicketStatus.Resolved)]
    [InlineData(TicketStatus.Closed)]
    public async Task Escalate_FromInvalidStatus_ThrowsConflict(TicketStatus invalid)
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, invalid);
        var handler = new EscalateTicketCommandHandler(db);

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(new EscalateTicketCommand(ticket.Id, "reason"), CancellationToken.None));
    }

    [Fact]
    public async Task Escalate_AppendsBothEscalatedAndStatusChangedEvents()
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, TicketStatus.InProgress);
        var handler = new EscalateTicketCommandHandler(db);

        await handler.Handle(new EscalateTicketCommand(ticket.Id, "SLA risk"), CancellationToken.None);

        var eventTypes = db.TicketEvents
            .Where(e => e.TicketId == ticket.Id)
            .Select(e => e.EventType)
            .ToList();

        Assert.Contains("TicketEscalated", eventTypes);
        Assert.Contains("TicketStatusChanged", eventTypes);
    }

    // ---- ReopenTicketCommand ----

    [Fact]
    public async Task Reopen_WithinWindow_TransitionsToInProgress()
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, TicketStatus.Resolved);
        ticket.ResolvedAt = DateTimeOffset.UtcNow.AddHours(-24); // within 48h window
        ticket.ResolutionDeadline = DateTimeOffset.UtcNow.AddDays(-1);
        ticket.ResolutionSlaPausedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        ticket.ResolutionSlaPausedSeconds = 600;
        db.SaveChanges();

        var handler = new ReopenTicketCommandHandler(db, new TestSlaPolicyService());
        var result = await handler.Handle(
            new ReopenTicketCommand(ticket.Id, "Customer is not satisfied."),
            CancellationToken.None);

        Assert.Equal(TicketStatus.InProgress, result.Status);
        Assert.Null(result.ResolvedAt);
        Assert.Null(db.Tickets.First(t => t.Id == ticket.Id).ResolutionSlaPausedAt);
        Assert.Equal(0, db.Tickets.First(t => t.Id == ticket.Id).ResolutionSlaPausedSeconds);
        Assert.True(result.ResolutionDeadline > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Reopen_AfterWindow_ThrowsConflict()
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, TicketStatus.Resolved);
        ticket.ResolvedAt = DateTimeOffset.UtcNow.AddHours(-49); // outside 48h window
        db.SaveChanges();

        var handler = new ReopenTicketCommandHandler(db, new TestSlaPolicyService());

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(new ReopenTicketCommand(ticket.Id, "too late"), CancellationToken.None));
    }

    [Theory]
    [InlineData(TicketStatus.Open)]
    [InlineData(TicketStatus.InProgress)]
    [InlineData(TicketStatus.Closed)]
    public async Task Reopen_FromNonResolvedStatus_ThrowsConflict(TicketStatus invalid)
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, invalid);
        var handler = new ReopenTicketCommandHandler(db, new TestSlaPolicyService());

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(new ReopenTicketCommand(ticket.Id, "reason"), CancellationToken.None));
    }

    // ---- ResolveTicketCommand ----

    [Theory]
    [InlineData(TicketStatus.InProgress)]
    [InlineData(TicketStatus.Escalated)]
    public async Task Resolve_FromInProgressOrEscalated_TransitionsToResolved(TicketStatus initial)
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, customer) = Seed(orgId, initial);
        var handler = new ResolveTicketCommandHandler(db);

        var result = await handler.Handle(
            new ResolveTicketCommand(ticket.Id, "Fixed", "Applied patch XYZ."),
            CancellationToken.None);

        Assert.Equal(TicketStatus.Resolved, result.Status);
        Assert.NotNull(result.ResolvedAt);
    }

    [Theory]
    [InlineData(TicketStatus.Resolved)]
    [InlineData(TicketStatus.Closed)]
    public async Task Resolve_AlreadyTerminal_ThrowsConflict(TicketStatus terminal)
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, terminal);
        var handler = new ResolveTicketCommandHandler(db);

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(new ResolveTicketCommand(ticket.Id, "cat", "notes"), CancellationToken.None));
    }

    // ---- AddTicketMessageCommand — state-machine side effects ----

    [Fact]
    public async Task AgentReply_RecordsFirstResponseAndTransitionsToWaitingForCustomer()
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, TicketStatus.InProgress);
        var handler = new AddTicketMessageCommandHandler(db);

        var result = await handler.Handle(
            new AddTicketMessageCommand(
                ticket.Id,
                Guid.NewGuid(),
                "Agent",
                MessageType.AgentReply,
                true,
                "We are investigating."),
            CancellationToken.None);

        var updated = db.Tickets.First(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.WaitingForCustomer, updated.Status);
        Assert.NotNull(updated.FirstRespondedAt);
        Assert.NotNull(updated.ResolutionSlaPausedAt);
        Assert.Contains(db.OutboxMessages, m => m.EventType == "TicketReplyEmailRequested" && m.AggregateId == ticket.Id.ToString());
    }

    [Fact]
    public async Task CustomerMessage_WhileWaiting_TransitionsToInProgress()
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, TicketStatus.WaitingForCustomer);
        ticket.ResolutionSlaPausedAt = DateTimeOffset.UtcNow.AddMinutes(-2);
        ticket.ResolutionDeadline = DateTimeOffset.UtcNow.AddHours(3);
        var priorDeadline = ticket.ResolutionDeadline.Value;
        db.SaveChanges();
        var handler = new AddTicketMessageCommandHandler(db);

        await handler.Handle(
            new AddTicketMessageCommand(
                ticket.Id,
                null,
                "Customer",
                MessageType.CustomerMessage,
                true,
                "Here is the info you asked for."),
            CancellationToken.None);

        var updated = db.Tickets.First(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.InProgress, updated.Status);
        Assert.Null(updated.ResolutionSlaPausedAt);
        Assert.True(updated.ResolutionSlaPausedSeconds >= 119);
        Assert.InRange((updated.ResolutionDeadline!.Value - priorDeadline).TotalSeconds, 119, 121);
    }

    [Fact]
    public async Task AddMessage_ToClosedTicket_ThrowsConflict()
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, TicketStatus.Closed);
        var handler = new AddTicketMessageCommandHandler(db);

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(
                new AddTicketMessageCommand(ticket.Id, null, "Agent", MessageType.InternalNote, false, "note"),
                CancellationToken.None));
    }

    // ---- AssignTicketCommand ----

    [Fact]
    public async Task Assign_ValidTicket_TransitionsToAssigned()
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, TicketStatus.Open);

        var agent = new User
        {
            OrganizationId = orgId,
            Email = "agent@example.com",
            FullName = "Support Agent",
            Role = Domain.Enums.UserRole.SupportAgent,
            Status = "Active",
            PasswordHash = "hash"
        };
        db.Users.Add(agent);
        db.SaveChanges();

        var handler = new AssignTicketCommandHandler(db);
        var result = await handler.Handle(
            new AssignTicketCommand(ticket.Id, agent.Id, null),
            CancellationToken.None);

        Assert.Equal(TicketStatus.Assigned, result.Status);
        Assert.Equal(agent.Id, result.AssignedAgentId);
    }

    [Fact]
    public async Task Assign_ToNonExistentAgent_ThrowsNotFound()
    {
        var orgId = Guid.NewGuid();
        var (db, ticket, _) = Seed(orgId, TicketStatus.Open);
        var handler = new AssignTicketCommandHandler(db);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(
                new AssignTicketCommand(ticket.Id, Guid.NewGuid(), null),
                CancellationToken.None));
    }

    private sealed class TestSlaPolicyService : ISlaPolicyService
    {
        public Task<(DateTimeOffset FirstResponseDeadline, DateTimeOffset ResolutionDeadline)> GetDeadlinesAsync(
            Guid organizationId, TicketPriority priority, string customerTier, DateTimeOffset createdAt,
            CancellationToken cancellationToken = default) =>
            Task.FromResult((createdAt.AddMinutes(60), createdAt.AddHours(8)));

        public Task<IReadOnlyList<SlaPolicyDto>> GetPoliciesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SlaPolicyDto>>([]);

        public Task SavePolicyAsync(SlaPolicyDto policy, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
