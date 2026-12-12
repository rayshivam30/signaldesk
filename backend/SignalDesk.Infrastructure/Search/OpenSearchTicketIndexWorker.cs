using System.Text;
using System.Text.Json;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SignalDesk.Application.Features.Tickets.DTOs;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Infrastructure.Search;

/// <summary>Periodically reconciles ticket documents from PostgreSQL into OpenSearch.</summary>
public sealed class OpenSearchTicketIndexWorker(
    IHttpClientFactory clients,
    IServiceScopeFactory scopes,
    ILogger<OpenSearchTicketIndexWorker> logger) : BackgroundService
{
    private const string IndexName = "signaldesk-tickets-v1";
    private const int BatchSize = 250;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private readonly HttpClient _http = clients.CreateClient("OpenSearch");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ReconcileAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "OpenSearch ticket reconciliation failed; it will retry next cycle"); }
            await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken);
        }
    }

    private async Task ReconcileAsync(CancellationToken ct)
    {
        using var indexExists = await _http.GetAsync(IndexName, ct);
        if (indexExists.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            using var create = await _http.PutAsJsonAsync(IndexName, new
            {
                mappings = new { properties = new Dictionary<string, object>
                {
                    ["id"] = new { type = "keyword" }, ["organizationId"] = new { type = "keyword" },
                    ["status"] = new { type = "keyword" }, ["priority"] = new { type = "keyword" },
                    ["assignedAgentId"] = new { type = "keyword" }, ["assignedTeamId"] = new { type = "keyword" },
                    ["subject"] = new { type = "text" }, ["description"] = new { type = "text" },
                    ["customerName"] = new { type = "text" }, ["customerEmail"] = new { type = "keyword" },
                    ["assignedAgentName"] = new { type = "text" }, ["assignedTeamName"] = new { type = "text" },
                    ["updatedAt"] = new { type = "date" }
                } }
            }, ct);
            create.EnsureSuccessStatusCode();
        }
        else indexExists.EnsureSuccessStatusCode();

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var count = await db.Tickets.IgnoreQueryFilters().CountAsync(ct);
        for (var offset = 0; offset < count; offset += BatchSize)
        {
            var tickets = await db.Tickets.IgnoreQueryFilters().AsNoTracking()
                .Include(t => t.Customer).Include(t => t.AssignedAgent).Include(t => t.AssignedTeam)
                .OrderBy(t => t.Id).Skip(offset).Take(BatchSize).ToListAsync(ct);
            if (tickets.Count == 0) continue;
            var bulk = new StringBuilder();
            foreach (var ticket in tickets)
            {
                var dto = new TicketDto(ticket.Id, ticket.TicketNumber, ticket.OrganizationId, ticket.CustomerId,
                    ticket.Customer?.Name ?? string.Empty, ticket.Customer?.Email ?? string.Empty,
                    ticket.AssignedAgentId, ticket.AssignedAgent?.FullName, ticket.AssignedTeamId,
                    ticket.AssignedTeam?.Name, ticket.Subject, ticket.Description, ticket.Status, ticket.Priority,
                    ticket.FirstResponseDeadline, ticket.ResolutionDeadline, ticket.FirstRespondedAt,
                    ticket.ResolvedAt, ticket.CreatedAt, ticket.UpdatedAt) { Version = ticket.Version, ResolutionSlaPausedAt = ticket.ResolutionSlaPausedAt };
                bulk.Append(JsonSerializer.Serialize(new { index = new { _index = IndexName, _id = ticket.Id } })).Append('\n');
                bulk.Append(JsonSerializer.Serialize(dto, JsonOptions)).Append('\n');
            }
            using var body = new StringContent(bulk.ToString(), Encoding.UTF8, "application/x-ndjson");
            using var response = await _http.PostAsync("_bulk", body, ct);
            response.EnsureSuccessStatusCode();
            using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (result.RootElement.TryGetProperty("errors", out var errors) && errors.GetBoolean())
                throw new InvalidOperationException("OpenSearch bulk indexing reported document errors.");
        }
        logger.LogInformation("Reconciled {TicketCount} tickets to OpenSearch", count);
    }
}
