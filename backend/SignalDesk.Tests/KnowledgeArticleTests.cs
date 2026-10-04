using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Knowledge.Commands;
using SignalDesk.Application.Features.Knowledge.Queries;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Tests;

/// <summary>
/// Unit tests for Knowledge Base CRUD, lifecycle transitions,
/// semantic search ranking, and outbox event emission.
/// </summary>
public class KnowledgeArticleTests
{
    // ── Helpers ────────────────────────────────────────────────────────────────

    private static ApplicationDbContext CreateContext(Guid orgId)
    {
        var tc = new TenantContext();
        tc.SetTenant(orgId);
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(opts, tc);
    }

    private static KnowledgeArticle SeedArticle(
        ApplicationDbContext db,
        Guid orgId,
        string status = "Draft",
        string title = "How to reset password",
        string category = "Account")
    {
        var article = new KnowledgeArticle
        {
            OrganizationId = orgId,
            Title    = title,
            Category = category,
            Content  = "Step 1: Click forgot password. Step 2: Check email.",
            Status   = status,
            Version  = 1
        };
        db.KnowledgeArticles.Add(article);
        db.SaveChanges();
        return article;
    }

    // Outbox spy
    private static FakeOutboxService MakeOutbox(ApplicationDbContext db) => new(db);

    private sealed class FakeOutboxService : IOutboxService
    {
        private readonly ApplicationDbContext _db;
        public List<(string EventType, string AggregateId, object Payload)> Events = new();

        public FakeOutboxService(ApplicationDbContext db) => _db = db;

        public void Enqueue(string eventType, string aggregateType,
            string aggregateId, Guid organizationId, object payload)
        {
            Events.Add((eventType, aggregateId, payload));
            // also write to outbox table so SaveChanges works
            _db.OutboxMessages.Add(new OutboxMessage
            {
                OrganizationId = organizationId,
                EventType      = eventType,
                AggregateType  = aggregateType,
                AggregateId    = aggregateId,
                CorrelationId  = Guid.NewGuid().ToString(),
                PayloadJson    = System.Text.Json.JsonSerializer.Serialize(payload),
            });
        }
    }

    // Embedding stub
    private sealed class StubEmbeddings : IEmbeddingService
    {
        public bool Called { get; private set; }
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
        {
            Called = true;
            // return a tiny deterministic vector
            return Task.FromResult(new float[] { 0.1f, 0.9f, 0.5f });
        }
    }

    private sealed class FailingEmbeddings : IEmbeddingService
    {
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
            => throw new HttpRequestException("Embedding provider down");
    }

    // ── CreateArticleCommand ───────────────────────────────────────────────────

    [Fact]
    public async Task Create_ValidArticle_ReturnsDraftWithVersionOne()
    {
        var orgId = Guid.NewGuid();
        var db    = CreateContext(orgId);
        var handler = new CreateArticleCommandHandler(db);

        var result = await handler.Handle(
            new CreateArticleCommand("Reset Password", "Account", "Step by step guide."),
            CancellationToken.None);

        Assert.Equal("Draft", result.Status);
        Assert.Equal(1, result.Version);
        Assert.Equal("Reset Password", result.Title);
    }

    [Fact]
    public async Task Create_PersistedInDb()
    {
        var orgId = Guid.NewGuid();
        var db    = CreateContext(orgId);
        var handler = new CreateArticleCommandHandler(db);

        var result = await handler.Handle(
            new CreateArticleCommand("Billing FAQ", "Billing", "Content here."),
            CancellationToken.None);

        var stored = await db.KnowledgeArticles.FindAsync(result.Id);
        Assert.NotNull(stored);
        Assert.Equal("Billing FAQ", stored!.Title);
    }

    // ── UpdateArticleCommand ───────────────────────────────────────────────────

    [Fact]
    public async Task Update_Draft_IncrementsVersionAndClearsEmbedding()
    {
        var orgId   = Guid.NewGuid();
        var db      = CreateContext(orgId);
        var article = SeedArticle(db, orgId);
        article.EmbeddingVector = new float[] { 0.1f, 0.2f };
        db.SaveChanges();

        var handler = new UpdateArticleCommandHandler(db);
        var result  = await handler.Handle(
            new UpdateArticleCommand(article.Id, "Updated Title", "Account", "New content."),
            CancellationToken.None);

        Assert.Equal(2, result.Version);
        Assert.Equal("Updated Title", result.Title);
        var stored = await db.KnowledgeArticles.FindAsync(article.Id);
        Assert.Null(stored!.EmbeddingVector);
    }

    [Fact]
    public async Task Update_Archived_ThrowsConflict()
    {
        var orgId   = Guid.NewGuid();
        var db      = CreateContext(orgId);
        var article = SeedArticle(db, orgId, status: "Archived");
        var handler = new UpdateArticleCommandHandler(db);

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(
                new UpdateArticleCommand(article.Id, "T", "C", "Content"),
                CancellationToken.None));
    }

    [Fact]
    public async Task Update_NonExistent_ThrowsNotFound()
    {
        var orgId   = Guid.NewGuid();
        var db      = CreateContext(orgId);
        var handler = new UpdateArticleCommandHandler(db);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(
                new UpdateArticleCommand(Guid.NewGuid(), "T", "C", "Content"),
                CancellationToken.None));
    }

    // ── PublishArticleCommand ──────────────────────────────────────────────────

    [Fact]
    public async Task Publish_Draft_SetsPublishedStatusAndEmbedding()
    {
        var orgId    = Guid.NewGuid();
        var db       = CreateContext(orgId);
        var article  = SeedArticle(db, orgId);
        var embed    = new StubEmbeddings();
        var outbox   = MakeOutbox(db);
        var handler  = new PublishArticleCommandHandler(db, embed, outbox);

        var result = await handler.Handle(
            new PublishArticleCommand(article.Id, Guid.NewGuid()),
            CancellationToken.None);

        Assert.Equal("Published", result.Status);
        Assert.NotNull(result.PublishedAt);
        Assert.True(embed.Called);

        var stored = await db.KnowledgeArticles.FindAsync(article.Id);
        Assert.NotNull(stored!.EmbeddingVector);
    }

    [Fact]
    public async Task Publish_EmitsKnowledgeArticlePublishedEvent()
    {
        var orgId   = Guid.NewGuid();
        var db      = CreateContext(orgId);
        var article = SeedArticle(db, orgId);
        var outbox  = MakeOutbox(db);
        var handler = new PublishArticleCommandHandler(db, new StubEmbeddings(), outbox);

        await handler.Handle(
            new PublishArticleCommand(article.Id, Guid.NewGuid()),
            CancellationToken.None);

        Assert.Single(outbox.Events);
        Assert.Equal("KnowledgeArticlePublished", outbox.Events[0].EventType);
        Assert.Equal(article.Id.ToString(), outbox.Events[0].AggregateId);
    }

    [Fact]
    public async Task Publish_EmbeddingFailure_StillPublishesWithNullVector()
    {
        var orgId   = Guid.NewGuid();
        var db      = CreateContext(orgId);
        var article = SeedArticle(db, orgId);
        var outbox  = MakeOutbox(db);
        var handler = new PublishArticleCommandHandler(db, new FailingEmbeddings(), outbox);

        var result = await handler.Handle(
            new PublishArticleCommand(article.Id, Guid.NewGuid()),
            CancellationToken.None);

        // Article publishes even when embedding fails
        Assert.Equal("Published", result.Status);
        var stored = await db.KnowledgeArticles.FindAsync(article.Id);
        Assert.Null(stored!.EmbeddingVector);
        // Event still emitted
        Assert.Single(outbox.Events);
    }

    [Fact]
    public async Task Publish_Archived_ThrowsConflict()
    {
        var orgId   = Guid.NewGuid();
        var db      = CreateContext(orgId);
        var article = SeedArticle(db, orgId, status: "Archived");
        var outbox  = MakeOutbox(db);
        var handler = new PublishArticleCommandHandler(db, new StubEmbeddings(), outbox);

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(
                new PublishArticleCommand(article.Id, Guid.NewGuid()),
                CancellationToken.None));
    }

    // ── ArchiveArticleCommand ──────────────────────────────────────────────────

    [Fact]
    public async Task Archive_Published_SetsArchivedStatus()
    {
        var orgId   = Guid.NewGuid();
        var db      = CreateContext(orgId);
        var article = SeedArticle(db, orgId, status: "Published");
        var handler = new ArchiveArticleCommandHandler(db);

        var result = await handler.Handle(
            new ArchiveArticleCommand(article.Id), CancellationToken.None);

        Assert.Equal("Archived", result.Status);
    }

    [Fact]
    public async Task Archive_AlreadyArchived_ThrowsConflict()
    {
        var orgId   = Guid.NewGuid();
        var db      = CreateContext(orgId);
        var article = SeedArticle(db, orgId, status: "Archived");
        var handler = new ArchiveArticleCommandHandler(db);

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(new ArchiveArticleCommand(article.Id), CancellationToken.None));
    }

    // ── GetArticlesQuery ───────────────────────────────────────────────────────

    [Fact]
    public async Task GetArticles_FilterByStatus_ReturnsOnlyMatching()
    {
        var orgId = Guid.NewGuid();
        var db    = CreateContext(orgId);
        SeedArticle(db, orgId, status: "Draft");
        SeedArticle(db, orgId, status: "Published", title: "Published Article");
        SeedArticle(db, orgId, status: "Archived",  title: "Archived Article");
        var handler = new GetArticlesQueryHandler(db);

        var result = await handler.Handle(
            new GetArticlesQuery(Status: "Published"), CancellationToken.None);

        Assert.Equal(1, result.Pagination.TotalCount);
        Assert.Equal("Published", result.Data[0].Status);
    }

    [Fact]
    public async Task GetArticles_PublishedOnlyModeDoesNotExposeDraftsOrArchivedArticles()
    {
        var orgId = Guid.NewGuid();
        var db = CreateContext(orgId);
        SeedArticle(db, orgId, status: "Draft", title: "Private draft");
        SeedArticle(db, orgId, status: "Published", title: "Public guide");
        SeedArticle(db, orgId, status: "Archived", title: "Archived guide");

        var result = await new GetArticlesQueryHandler(db).Handle(
            new GetArticlesQuery(PublishedOnly: true), CancellationToken.None);

        var onlyArticle = Assert.Single(result.Data);
        Assert.Equal("Published", onlyArticle.Status);
        Assert.Equal("Public guide", onlyArticle.Title);
    }

    [Fact]
    public async Task GetArticleById_PublishedOnlyModeReturnsNotFoundForDraft()
    {
        var orgId = Guid.NewGuid();
        var db = CreateContext(orgId);
        var draft = SeedArticle(db, orgId, status: "Draft");

        await Assert.ThrowsAsync<NotFoundException>(() =>
            new GetArticleByIdQueryHandler(db).Handle(
                new GetArticleByIdQuery(draft.Id, PublishedOnly: true), CancellationToken.None));
    }

    [Fact]
    public async Task GetArticles_SearchByTitle_ReturnsMatching()
    {
        var orgId = Guid.NewGuid();
        var db    = CreateContext(orgId);
        SeedArticle(db, orgId, title: "Reset Password Guide");
        SeedArticle(db, orgId, title: "Billing Invoices FAQ");
        var handler = new GetArticlesQueryHandler(db);

        var result = await handler.Handle(
            new GetArticlesQuery(Search: "billing"), CancellationToken.None);

        Assert.Equal(1, result.Pagination.TotalCount);
        Assert.Contains("Billing", result.Data[0].Title);
    }

    [Fact]
    public async Task GetArticles_Pagination_ReturnsCorrectPage()
    {
        var orgId = Guid.NewGuid();
        var db    = CreateContext(orgId);
        for (int i = 0; i < 5; i++)
            SeedArticle(db, orgId, title: $"Article {i}");
        var handler = new GetArticlesQueryHandler(db);

        var result = await handler.Handle(
            new GetArticlesQuery(Page: 2, PageSize: 2), CancellationToken.None);

        Assert.Equal(2, result.Data.Count);
        Assert.Equal(5, result.Pagination.TotalCount);
        Assert.Equal(3, result.Pagination.TotalPages);
    }

    // ── SearchArticlesQuery ────────────────────────────────────────────────────

    [Fact]
    public async Task Search_WithEmbeddings_RanksByCosineSimilarity()
    {
        var orgId = Guid.NewGuid();
        var db    = CreateContext(orgId);

        // Article A: vector pointing toward query
        var a = SeedArticle(db, orgId, status: "Published", title: "Relevant");
        a.EmbeddingVector = new float[] { 1f, 0f, 0f };

        // Article B: orthogonal — low similarity
        var b = SeedArticle(db, orgId, status: "Published", title: "Unrelated");
        b.EmbeddingVector = new float[] { 0f, 1f, 0f };
        db.SaveChanges();

        // Stub returns vector close to Article A
        var stubEmbed = new FixedEmbeddingService(new float[] { 0.9f, 0.1f, 0f });
        var handler   = new SearchArticlesQueryHandler(db, stubEmbed);

        var results = await handler.Handle(
            new SearchArticlesQuery("query", TopK: 2), CancellationToken.None);

        Assert.Equal(2, results.Count);
        Assert.Equal("Relevant", results[0].Title);
    }

    [Fact]
    public async Task Search_EmbeddingFails_FallsBackToKeywordRanking()
    {
        var orgId = Guid.NewGuid();
        var db    = CreateContext(orgId);
        SeedArticle(db, orgId, status: "Published", title: "Password Reset Steps");
        SeedArticle(db, orgId, status: "Published", title: "Billing Invoice Guide");
        var handler = new SearchArticlesQueryHandler(db, new FailingEmbeddings());

        var results = await handler.Handle(
            new SearchArticlesQuery("password reset", TopK: 1), CancellationToken.None);

        Assert.Single(results);
        Assert.Contains("Password", results[0].Title);
    }

    [Fact]
    public async Task Search_NoDraftOrArchivedArticlesReturned()
    {
        var orgId = Guid.NewGuid();
        var db    = CreateContext(orgId);
        SeedArticle(db, orgId, status: "Draft",    title: "Secret Draft");
        SeedArticle(db, orgId, status: "Archived", title: "Old Guide");
        SeedArticle(db, orgId, status: "Published",title: "Public Guide");
        var handler = new SearchArticlesQueryHandler(db, new StubEmbeddings());

        var results = await handler.Handle(
            new SearchArticlesQuery("guide", TopK: 10), CancellationToken.None);

        Assert.All(results, r => Assert.Equal("Published", r.Status));
    }

    private sealed class FixedEmbeddingService : IEmbeddingService
    {
        private readonly float[] _vec;
        public FixedEmbeddingService(float[] vec) => _vec = vec;
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
            => Task.FromResult(_vec);
    }
}
