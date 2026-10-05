using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Messaging;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Tests;

public class OutboxPublisherTests
{
    // ---- Helpers ----

    private static ApplicationDbContext CreateContext(Guid orgId)
    {
        var tenantContext = new TenantContext();
        tenantContext.SetTenant(orgId);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options, tenantContext);
    }

    private static OutboxPublisherService CreateService(
        IServiceScopeFactory scopeFactory,
        IMessageBroker broker)
    {
        var options = Options.Create(new OutboxPublisherOptions
        {
            BatchSize = 10,
            PollingIntervalSeconds = 1
        });

        return new OutboxPublisherService(
            scopeFactory,
            broker,
            NullLogger<OutboxPublisherService>.Instance,
            options);
    }

    // ---- Tests ----

    [Fact]
    public async Task ProcessBatch_WhenPendingMessages_PublishesAndMarksProcessed()
    {
        var orgId = Guid.NewGuid();
        var db = CreateContext(orgId);

        // Seed a pending outbox message directly (bypassing tenant guard via raw attach)
        var msg = new OutboxMessage
        {
            OrganizationId = orgId,
            EventType = "TicketCreated",
            AggregateType = "Ticket",
            AggregateId = Guid.NewGuid().ToString(),
            CorrelationId = Guid.NewGuid().ToString(),
            PayloadJson = "{\"ticketId\":\"abc\"}",
            Status = "Pending",
            RetryCount = 0
        };
        db.OutboxMessages.Add(msg);
        await db.SaveChangesAsync();

        var publishedEvents = new List<string>();
        var broker = new RecordingBroker(publishedEvents);

        var services = new ServiceCollection();
        services.AddSingleton(db);
        var provider = services.BuildServiceProvider();

        var scopeFactory = new FakeScopeFactory(db);
        var service = CreateService(scopeFactory, broker);

        await service.ProcessBatchAsync(CancellationToken.None);

        // Message should have been published
        Assert.Single(publishedEvents);
        Assert.Contains("TicketCreated", publishedEvents[0]);

        // Status should be Processed
        var updated = await db.OutboxMessages.IgnoreQueryFilters()
            .SingleAsync(m => m.Id == msg.Id);
        Assert.Equal("Processed", updated.Status);
        Assert.NotNull(updated.ProcessedAt);
    }

    [Fact]
    public async Task ProcessBatch_PreservesTheEventEnvelopeFieldsForTheBrokerContract()
    {
        var organizationId = Guid.NewGuid();
        var db = CreateContext(organizationId);
        var message = new OutboxMessage
        {
            OrganizationId = organizationId,
            EventType = "TicketCreated",
            AggregateType = "Ticket",
            AggregateId = "ticket-42",
            CorrelationId = "correlation-42",
            TraceParent = "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
            PayloadJson = "{\"ticketId\":\"ticket-42\"}",
            Status = "Pending"
        };
        db.OutboxMessages.Add(message);
        await db.SaveChangesAsync();

        var broker = new CapturingBroker();
        await CreateService(new FakeScopeFactory(db), broker).ProcessBatchAsync(CancellationToken.None);

        var published = Assert.Single(broker.Messages);
        Assert.Equal(message.EventType, published.EventType);
        Assert.Equal(message.AggregateType, published.AggregateType);
        Assert.Equal(message.AggregateId, published.AggregateId);
        Assert.Equal(message.CorrelationId, published.CorrelationId);
        Assert.Equal(message.OrganizationId, published.OrganizationId);
        Assert.Equal(message.PayloadJson, published.PayloadJson);
        Assert.Equal(message.TraceParent, published.TraceParent);
    }

    [Fact]
    public async Task ProcessBatch_WhenBrokerFails_IncrementsRetryCount()
    {
        var orgId = Guid.NewGuid();
        var db = CreateContext(orgId);

        var msg = new OutboxMessage
        {
            OrganizationId = orgId,
            EventType = "TicketCreated",
            AggregateType = "Ticket",
            AggregateId = Guid.NewGuid().ToString(),
            CorrelationId = Guid.NewGuid().ToString(),
            PayloadJson = "{}",
            Status = "Pending",
            RetryCount = 0
        };
        db.OutboxMessages.Add(msg);
        await db.SaveChangesAsync();

        var broker = new FailingBroker();
        var scopeFactory = new FakeScopeFactory(db);
        var service = CreateService(scopeFactory, broker);

        await service.ProcessBatchAsync(CancellationToken.None);

        var updated = await db.OutboxMessages.IgnoreQueryFilters()
            .SingleAsync(m => m.Id == msg.Id);
        Assert.Equal(1, updated.RetryCount);
        Assert.Equal("Pending", updated.Status); // not yet at MaxRetries
        Assert.NotNull(updated.ErrorMessage);
    }

    [Fact]
    public async Task ProcessBatch_WhenShutdownCancelsPublish_LeavesMessagePendingForNextProcess()
    {
        var orgId = Guid.NewGuid();
        var db = CreateContext(orgId);
        var message = new OutboxMessage
        {
            OrganizationId = orgId,
            EventType = "TicketCreated",
            AggregateType = "Ticket",
            AggregateId = Guid.NewGuid().ToString(),
            CorrelationId = Guid.NewGuid().ToString(),
            PayloadJson = "{}",
            Status = "Pending",
            RetryCount = 0
        };
        db.OutboxMessages.Add(message);
        await db.SaveChangesAsync();

        using var cancellation = new CancellationTokenSource();
        var service = CreateService(
            new FakeScopeFactory(db),
            new CancellingBroker(cancellation));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.ProcessBatchAsync(cancellation.Token));

        var unchanged = await db.OutboxMessages.IgnoreQueryFilters()
            .SingleAsync(row => row.Id == message.Id);
        Assert.Equal("Pending", unchanged.Status);
        Assert.Equal(0, unchanged.RetryCount);
        Assert.Null(unchanged.ErrorMessage);
    }

    [Fact]
    public async Task ProcessBatch_AfterMaxRetries_MarksAsFailed()
    {
        var orgId = Guid.NewGuid();
        var db = CreateContext(orgId);

        // Start at RetryCount = 2 so one more failure tips it to Failed
        var msg = new OutboxMessage
        {
            OrganizationId = orgId,
            EventType = "TicketCreated",
            AggregateType = "Ticket",
            AggregateId = Guid.NewGuid().ToString(),
            CorrelationId = Guid.NewGuid().ToString(),
            PayloadJson = "{}",
            Status = "Pending",
            RetryCount = 2
        };
        db.OutboxMessages.Add(msg);
        await db.SaveChangesAsync();

        var broker = new FailingBroker();
        var scopeFactory = new FakeScopeFactory(db);
        var service = CreateService(scopeFactory, broker);

        await service.ProcessBatchAsync(CancellationToken.None);

        var updated = await db.OutboxMessages.IgnoreQueryFilters()
            .SingleAsync(m => m.Id == msg.Id);
        Assert.Equal("Failed", updated.Status);
        Assert.Equal(3, updated.RetryCount);
    }

    [Fact]
    public async Task ProcessBatch_WhenNoMessages_DoesNotCallBroker()
    {
        var orgId = Guid.NewGuid();
        var db = CreateContext(orgId);
        // No messages seeded

        var broker = new RecordingBroker(new List<string>());
        var scopeFactory = new FakeScopeFactory(db);
        var service = CreateService(scopeFactory, broker);

        // Should complete without error
        await service.ProcessBatchAsync(CancellationToken.None);

        Assert.Equal(0, broker.CallCount);
    }

    [Fact]
    public async Task ProcessBatch_SkipsAlreadyProcessedMessages()
    {
        var orgId = Guid.NewGuid();
        var db = CreateContext(orgId);

        var msg = new OutboxMessage
        {
            OrganizationId = orgId,
            EventType = "TicketCreated",
            AggregateType = "Ticket",
            AggregateId = Guid.NewGuid().ToString(),
            CorrelationId = Guid.NewGuid().ToString(),
            PayloadJson = "{}",
            Status = "Processed",   // already done
            RetryCount = 0
        };
        db.OutboxMessages.Add(msg);
        await db.SaveChangesAsync();

        var broker = new RecordingBroker(new List<string>());
        var scopeFactory = new FakeScopeFactory(db);
        var service = CreateService(scopeFactory, broker);

        await service.ProcessBatchAsync(CancellationToken.None);

        Assert.Equal(0, broker.CallCount);
    }

    [Fact]
    public async Task ProcessBatch_LeavesEmailRequestsForTheEmailWorker()
    {
        var organizationId = Guid.NewGuid();
        var db = CreateContext(organizationId);
        db.OutboxMessages.AddRange(
            new OutboxMessage
            {
                OrganizationId = organizationId,
                EventType = "TicketReplyEmailRequested",
                AggregateType = "Ticket",
                AggregateId = Guid.NewGuid().ToString(),
                CorrelationId = Guid.NewGuid().ToString(),
                PayloadJson = "{}"
            },
            new OutboxMessage
            {
                OrganizationId = organizationId,
                EventType = "AccountEmailRequested",
                AggregateType = "User",
                AggregateId = Guid.NewGuid().ToString(),
                CorrelationId = Guid.NewGuid().ToString(),
                PayloadJson = "{}"
            });
        await db.SaveChangesAsync();

        var broker = new RecordingBroker([]);
        await CreateService(new FakeScopeFactory(db), broker).ProcessBatchAsync(CancellationToken.None);

        Assert.Equal(0, broker.CallCount);
        Assert.All(await db.OutboxMessages.IgnoreQueryFilters().ToListAsync(), message =>
            Assert.Equal("Pending", message.Status));
    }

    // ---- Test Doubles ----

    private sealed class RecordingBroker : IMessageBroker
    {
        private readonly List<string> _log;
        public int CallCount => _log.Count;

        public RecordingBroker(List<string> log) => _log = log;

        public Task PublishAsync(
            string eventType,
            string aggregateType,
            string aggregateId,
            string correlationId,
            Guid organizationId,
            string payloadJson,
            CancellationToken cancellationToken = default,
            string? traceParent = null)
        {
            _log.Add(eventType);
            return Task.CompletedTask;
        }
    }

    private sealed class FailingBroker : IMessageBroker
    {
        public Task PublishAsync(
            string eventType,
            string aggregateType,
            string aggregateId,
            string correlationId,
            Guid organizationId,
            string payloadJson,
            CancellationToken cancellationToken = default,
            string? traceParent = null)
            => throw new InvalidOperationException("Broker unavailable");
    }

    private sealed class CancellingBroker : IMessageBroker
    {
        private readonly CancellationTokenSource _cancellation;

        public CancellingBroker(CancellationTokenSource cancellation) => _cancellation = cancellation;

        public Task PublishAsync(
            string eventType,
            string aggregateType,
            string aggregateId,
            string correlationId,
            Guid organizationId,
            string payloadJson,
            CancellationToken cancellationToken = default,
            string? traceParent = null)
        {
            _cancellation.Cancel();
            return Task.FromCanceled(_cancellation.Token);
        }
    }

    private sealed class CapturingBroker : IMessageBroker
    {
        public List<PublishedMessage> Messages { get; } = [];

        public Task PublishAsync(
            string eventType,
            string aggregateType,
            string aggregateId,
            string correlationId,
            Guid organizationId,
            string payloadJson,
            CancellationToken cancellationToken = default,
            string? traceParent = null)
        {
            Messages.Add(new PublishedMessage(eventType, aggregateType, aggregateId,
                correlationId, organizationId, payloadJson, traceParent));
            return Task.CompletedTask;
        }
    }

    private sealed record PublishedMessage(
        string EventType,
        string AggregateType,
        string AggregateId,
        string CorrelationId,
        Guid OrganizationId,
        string PayloadJson,
        string? TraceParent);

    private sealed class FakeScopeFactory : IServiceScopeFactory
    {
        private readonly ApplicationDbContext _db;
        public FakeScopeFactory(ApplicationDbContext db) => _db = db;

        public IServiceScope CreateScope() => new FakeScope(_db);
    }

    private sealed class FakeScope : IServiceScope, IAsyncDisposable
    {
        public IServiceProvider ServiceProvider { get; }

        public FakeScope(ApplicationDbContext db)
        {
            var services = new ServiceCollection();
            services.AddSingleton(db);
            ServiceProvider = services.BuildServiceProvider();
        }

        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
