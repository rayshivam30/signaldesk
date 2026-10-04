using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Messaging;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Infrastructure.AI;

/// <summary>Consumes article publication events and asynchronously builds chunk embeddings.</summary>
public sealed class KnowledgeIndexingWorker : BackgroundService
{
    private const string Queue = "signaldesk.knowledge.index";
    private readonly IServiceScopeFactory _scopes;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<KnowledgeIndexingWorker> _logger;
    private IConnection? _connection;
    private IChannel? _channel;

    public KnowledgeIndexingWorker(IServiceScopeFactory scopes, IOptions<RabbitMqOptions> options, ILogger<KnowledgeIndexingWorker> logger)
    { _scopes = scopes; _options = options.Value; _logger = logger; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var factory = new ConnectionFactory { HostName = _options.Host, Port = _options.Port, UserName = _options.Username, Password = _options.Password, AutomaticRecoveryEnabled = true };
            _connection = await factory.CreateConnectionAsync("SignalDesk.KnowledgeIndexingWorker", stoppingToken);
            _channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);
            await _channel.ExchangeDeclareAsync(_options.ExchangeName, ExchangeType.Topic, durable: true, cancellationToken: stoppingToken);
            await _channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);
            await _channel.QueueBindAsync(Queue, _options.ExchangeName, "KnowledgeArticle.KnowledgeArticlePublished", cancellationToken: stoppingToken);
            await _channel.BasicQosAsync(0, 1, false, stoppingToken);
            var consumer = new AsyncEventingBasicConsumer(_channel);
            consumer.ReceivedAsync += async (_, ea) =>
            {
                try { await IndexAsync(Encoding.UTF8.GetString(ea.Body.Span), stoppingToken); await _channel.BasicAckAsync(ea.DeliveryTag, false, stoppingToken); }
                catch (Exception ex) { _logger.LogError(ex, "Knowledge article indexing failed"); await _channel.BasicNackAsync(ea.DeliveryTag, false, requeue: false, stoppingToken); }
            };
            await _channel.BasicConsumeAsync(Queue, autoAck: false, consumer, stoppingToken);
            await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception ex) { _logger.LogError(ex, "Knowledge indexing consumer failed to start"); }
        finally { if (_channel is not null) await _channel.DisposeAsync(); if (_connection is not null) await _connection.DisposeAsync(); }
    }

    private async Task IndexAsync(string json, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(json);
        var payload = doc.RootElement.GetProperty("payload");
        if (payload.ValueKind == JsonValueKind.String) payload = JsonDocument.Parse(payload.GetString()!).RootElement.Clone();
        var articleId = payload.GetProperty("articleId").GetGuid();
        var organizationId = doc.RootElement.GetProperty("organizationId").GetGuid();
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenant.SetTenant(organizationId);
        var article = await db.KnowledgeArticles.IgnoreQueryFilters().SingleOrDefaultAsync(a => a.Id == articleId && a.OrganizationId == organizationId, ct);
        if (article is null || article.Status != "Published") return;
        var prior = await db.KnowledgeArticleChunks.IgnoreQueryFilters().Where(c => c.KnowledgeArticleId == articleId && c.OrganizationId == organizationId).ToListAsync(ct);
        db.KnowledgeArticleChunks.RemoveRange(prior);
        var embedder = scope.ServiceProvider.GetRequiredService<IEmbeddingService>();
        var chunks = Split($"{article.Title}\n\n{article.Content}");
        for (var i = 0; i < chunks.Count; i++)
        {
            float[]? vector = null;
            try { vector = await embedder.EmbedAsync(chunks[i], ct); }
            catch (Exception ex) { _logger.LogWarning(ex, "Could not embed article {ArticleId} chunk {ChunkIndex}; keyword retrieval remains available", articleId, i); }
            db.KnowledgeArticleChunks.Add(new KnowledgeArticleChunk { OrganizationId = organizationId, KnowledgeArticleId = articleId, ArticleVersion = article.Version, ChunkIndex = i, Content = chunks[i], EmbeddingVector = vector });
        }
        await db.SaveChangesAsync(ct);
    }

    private static List<string> Split(string text)
    {
        const int size = 1200, overlap = 150;
        var parts = new List<string>();
        for (var start = 0; start < text.Length; start += size - overlap)
        {
            var end = Math.Min(start + size, text.Length);
            if (end < text.Length) { var boundary = text.LastIndexOf(' ', end, end - start); if (boundary > start + size / 2) end = boundary; }
            parts.Add(text[start..end].Trim());
            if (end == text.Length) break;
            start = end - (size - overlap);
        }
        return parts.Where(x => x.Length > 0).ToList();
    }
}
