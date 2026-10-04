using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure.AI;
using SignalDesk.Infrastructure.Messaging;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Tests;

public class AiTriageWorkerTests
{
    // ---- Helpers ----

    private static (ApplicationDbContext db, AiTriageWorker worker) Create(
        Guid orgId,
        IAiAnalysisService aiService)
    {
        var tenantContext = new TenantContext();
        tenantContext.SetTenant(orgId);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var db = new ApplicationDbContext(options, tenantContext);

        // Build a DI scope factory that provides ApplicationDbContext, ITenantContext, IOutboxService
        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton<ITenantContext>(tenantContext);
        services.AddScoped<IOutboxService>(sp => new OutboxService(db));
        var provider = services.BuildServiceProvider();

        var worker = new AiTriageWorker(
            new FakeScopeFactory(db, tenantContext),
            aiService,
            NullLogger<AiTriageWorker>.Instance,
            Options.Create(new RabbitMqOptions()));

        return (db, worker);
    }

    private static (Customer customer, Ticket ticket) SeedTicket(ApplicationDbContext db, Guid orgId)
    {
        var customer = new Customer
        {
            OrganizationId = orgId,
            Email = "tester@example.com",
            Name = "Test User",
            Company = "Acme",
            Tier = "Premium"
        };
        db.Customers.Add(customer);
        db.SaveChanges();

        var ticket = new Ticket
        {
            OrganizationId = orgId,
            CustomerId = customer.Id,
            Subject = "Cannot log in",
            Description = "I get a 401 on the login page.",
            Status = TicketStatus.Open,
            Priority = TicketPriority.High
        };
        db.Tickets.Add(ticket);
        db.SaveChanges();

        return (customer, ticket);
    }

    private static string BuildEnvelope(Guid ticketId, Guid orgId) =>
        JsonSerializer.Serialize(new
        {
            eventType = "TicketCreated",
            aggregateId = ticketId.ToString(),
            correlationId = ticketId.ToString("N"),
            organizationId = orgId,
            occurredAt = DateTimeOffset.UtcNow,
            payload = new
            {
                ticketId,
                subject = "Cannot log in",
                priority = "High",
                customerId = Guid.NewGuid()
            }
        });

    // ---- Tests ----

    [Fact]
    public async Task ProcessMessage_SuccessfulAnalysis_PersistsCompletedAiRun()
    {
        var orgId = Guid.NewGuid();
        var (db, worker) = Create(orgId, new FakeAiService());
        var (_, ticket) = SeedTicket(db, orgId);

        await worker.ProcessMessageAsync(BuildEnvelope(ticket.Id, orgId), CancellationToken.None);

        var aiRun = await db.AiRuns.IgnoreQueryFilters()
            .SingleAsync(r => r.TicketId == ticket.Id);

        Assert.Equal("Completed", aiRun.Status);
        Assert.Equal("Triage", aiRun.RunType);
        Assert.Equal(ticket.Id.ToString("N"), aiRun.EventId);
        Assert.NotNull(aiRun.ParsedOutputJson);
        Assert.Null(aiRun.ErrorMessage);
    }

    [Fact]
    public async Task ProcessMessage_SuccessfulAnalysis_PopulatesParsedOutput()
    {
        var orgId = Guid.NewGuid();
        var (db, worker) = Create(orgId, new FakeAiService());
        var (_, ticket) = SeedTicket(db, orgId);

        await worker.ProcessMessageAsync(BuildEnvelope(ticket.Id, orgId), CancellationToken.None);

        var aiRun = await db.AiRuns.IgnoreQueryFilters()
            .SingleAsync(r => r.TicketId == ticket.Id);

        using var doc = JsonDocument.Parse(aiRun.ParsedOutputJson);
        var root = doc.RootElement;
        Assert.Equal("Authentication", root.GetProperty("detectedCategory").GetString());
        Assert.Equal("Frustrated", root.GetProperty("detectedSentiment").GetString());
    }

    [Fact]
    public async Task ProcessMessage_SuccessfulAnalysis_EnqueuesOutboxEvent()
    {
        var orgId = Guid.NewGuid();
        var (db, worker) = Create(orgId, new FakeAiService());
        var (_, ticket) = SeedTicket(db, orgId);

        await worker.ProcessMessageAsync(BuildEnvelope(ticket.Id, orgId), CancellationToken.None);

        var outboxMsg = await db.OutboxMessages.IgnoreQueryFilters()
            .SingleAsync(m => m.EventType == "AIAnalysisCompleted");

        Assert.Equal("Ticket", outboxMsg.AggregateType);
        Assert.Equal(ticket.Id.ToString(), outboxMsg.AggregateId);
    }

    [Fact]
    public async Task ProcessMessage_DuplicateSuccessfulEvent_DoesNotRepeatAiOrCompletionEvent()
    {
        var orgId = Guid.NewGuid();
        var aiService = new CountingAiService();
        var (db, worker) = Create(orgId, aiService);
        var (_, ticket) = SeedTicket(db, orgId);
        var envelope = BuildEnvelope(ticket.Id, orgId);

        await worker.ProcessMessageAsync(envelope, CancellationToken.None);
        await worker.ProcessMessageAsync(envelope, CancellationToken.None);

        Assert.Equal(1, aiService.CallCount);
        Assert.Single(await db.AiRuns.IgnoreQueryFilters()
            .Where(run => run.TicketId == ticket.Id && run.RunType == "Triage")
            .ToListAsync());
        Assert.Single(await db.OutboxMessages.IgnoreQueryFilters()
            .Where(message => message.EventType == "AIAnalysisCompleted")
            .ToListAsync());
    }

    [Fact]
    public async Task ProcessMessage_AiFailure_PersistsFailedAiRunWithoutEnqueueingEvent()
    {
        var orgId = Guid.NewGuid();
        var (db, worker) = Create(orgId, new AlwaysFailAiService());
        var (_, ticket) = SeedTicket(db, orgId);

        await worker.ProcessMessageAsync(BuildEnvelope(ticket.Id, orgId), CancellationToken.None);

        var aiRun = await db.AiRuns.IgnoreQueryFilters()
            .SingleAsync(r => r.TicketId == ticket.Id);

        Assert.Equal("Failed", aiRun.Status);
        Assert.NotNull(aiRun.ErrorMessage);

        var outboxCount = await db.OutboxMessages.IgnoreQueryFilters()
            .CountAsync(m => m.EventType == "AIAnalysisCompleted");
        Assert.Equal(0, outboxCount);
    }

    [Fact]
    public async Task ProcessMessage_TransientAiOutage_RetriesAndCompletes()
    {
        var orgId = Guid.NewGuid();
        var aiService = new RecoveringAiService();
        var (db, worker) = Create(orgId, aiService);
        var (_, ticket) = SeedTicket(db, orgId);

        await worker.ProcessMessageAsync(BuildEnvelope(ticket.Id, orgId), CancellationToken.None);

        var aiRun = await db.AiRuns.IgnoreQueryFilters()
            .SingleAsync(run => run.TicketId == ticket.Id);
        Assert.Equal(2, aiService.CallCount);
        Assert.Equal("Completed", aiRun.Status);
        Assert.Single(await db.OutboxMessages.IgnoreQueryFilters()
            .Where(message => message.EventType == "AIAnalysisCompleted")
            .ToListAsync());
    }

    [Fact]
    public async Task ProcessMessage_UnknownTicket_SkipsWithoutError()
    {
        var orgId = Guid.NewGuid();
        var (db, worker) = Create(orgId, new FakeAiService());
        // No ticket seeded

        // Should complete without throwing
        await worker.ProcessMessageAsync(BuildEnvelope(Guid.NewGuid(), orgId), CancellationToken.None);

        var count = await db.AiRuns.IgnoreQueryFilters().CountAsync();
        Assert.Equal(0, count);
    }

    // ---- Test doubles ----

    private sealed class FakeAiService : IAiAnalysisService
    {
        public Task<AiTriageResult> AnalyzeTicketAsync(
            AiTriageRequest request,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new AiTriageResult(
                DetectedCategory: "Authentication",
                DetectedSentiment: "Frustrated",
                UrgencyScore: 0.75,
                KeySummaryPoints: new[] { "User cannot log in", "401 error on login page" },
                SuggestedResponseDraft: "Hello, I'll check your account permissions now.",
                ModelName: "gpt-4o-mini",
                ModelVersion: "gpt-4o-mini",
                TokenUsageTotal: 350,
                LatencyMs: 800,
                RawResponseJson: "{\"model\":\"gpt-4o-mini\",\"choices\":[{\"message\":{\"content\":\"{}\"}}]}"));
        }
    }

    private sealed class AlwaysFailAiService : IAiAnalysisService
    {
        public Task<AiTriageResult> AnalyzeTicketAsync(
            AiTriageRequest request,
            CancellationToken cancellationToken = default)
            => throw new HttpRequestException("AI provider unavailable");
    }

    private sealed class CountingAiService : IAiAnalysisService
    {
        private readonly FakeAiService _inner = new();
        public int CallCount { get; private set; }

        public Task<AiTriageResult> AnalyzeTicketAsync(
            AiTriageRequest request,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return _inner.AnalyzeTicketAsync(request, cancellationToken);
        }
    }

    private sealed class RecoveringAiService : IAiAnalysisService
    {
        private readonly FakeAiService _inner = new();
        public int CallCount { get; private set; }

        public Task<AiTriageResult> AnalyzeTicketAsync(
            AiTriageRequest request,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            if (CallCount == 1)
                throw new TaskCanceledException("Simulated AI provider timeout");

            return _inner.AnalyzeTicketAsync(request, cancellationToken);
        }
    }

    private sealed class FakeScopeFactory : IServiceScopeFactory
    {
        private readonly ApplicationDbContext _db;
        private readonly TenantContext _tenantContext;

        public FakeScopeFactory(ApplicationDbContext db, TenantContext tenantContext)
        {
            _db = db;
            _tenantContext = tenantContext;
        }

        public IServiceScope CreateScope() => new FakeScope(_db, _tenantContext);
    }

    private sealed class FakeScope : IServiceScope
    {
        public IServiceProvider ServiceProvider { get; }

        public FakeScope(ApplicationDbContext db, TenantContext tenantContext)
        {
            var services = new ServiceCollection();
            services.AddSingleton(db);
            services.AddSingleton<ITenantContext>(tenantContext);
            services.AddScoped<IOutboxService>(sp => new OutboxService(db));
            ServiceProvider = services.BuildServiceProvider();
        }

        public void Dispose() { }
    }
}
