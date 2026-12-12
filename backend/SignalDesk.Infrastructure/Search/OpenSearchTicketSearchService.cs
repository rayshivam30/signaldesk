using System.Text.Json;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Tickets.DTOs;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Infrastructure.Search;

public sealed class OpenSearchTicketSearchService : ITicketSearchService
{
    private const string IndexName = "signaldesk-tickets-v1";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private readonly HttpClient _http;
    private readonly IApplicationDbContext _db;
    private readonly ILogger<OpenSearchTicketSearchService> _logger;

    public OpenSearchTicketSearchService(IHttpClientFactory clients, IApplicationDbContext db, ILogger<OpenSearchTicketSearchService> logger)
    { _http = clients.CreateClient("OpenSearch"); _db = db; _logger = logger; }

    public async Task<PagedResult<TicketDto>> SearchAsync(Guid organizationId, string query, int page, int pageSize, TicketSearchFilters filters, CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        try
        {
            var clauses = new List<object> { new { term = new Dictionary<string, object> { ["organizationId"] = organizationId } } };
            if (Enum.TryParse<TicketStatus>(filters.Status, true, out var status))
                clauses.Add(new { term = new Dictionary<string, object> { ["status"] = status.ToString() } });
            if (Enum.TryParse<TicketPriority>(filters.Priority, true, out var priority))
                clauses.Add(new { term = new Dictionary<string, object> { ["priority"] = priority.ToString() } });
            if (filters.AssignedAgentId.HasValue)
                clauses.Add(new { term = new Dictionary<string, object> { ["assignedAgentId"] = filters.AssignedAgentId.Value } });

            var body = new
            {
                from = (page - 1) * pageSize,
                size = pageSize,
                track_total_hits = true,
                query = new { @bool = new { must = new[] { new { multi_match = new { query, fields = new[] { "subject^4", "description^2", "customerName", "customerEmail", "assignedAgentName", "assignedTeamName" }, type = "best_fields", fuzziness = "AUTO" } } }, filter = clauses } }
            };
            using var response = await _http.PostAsJsonAsync($"{IndexName}/_search", body, JsonOptions, cancellationToken);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = json.RootElement;
            var totalNode = root.GetProperty("hits").GetProperty("total");
            var total = totalNode.ValueKind == JsonValueKind.Object ? totalNode.GetProperty("value").GetInt32() : totalNode.GetInt32();
            var items = root.GetProperty("hits").GetProperty("hits").EnumerateArray()
                .Select(hit => hit.GetProperty("_source").Deserialize<TicketDto>(JsonOptions))
                .Where(ticket => ticket is not null).Cast<TicketDto>().ToList();
            if (items.Count == 0)
                return await SearchPostgresAsync(organizationId, query, page, pageSize, filters, cancellationToken);
            return PagedResult<TicketDto>.Create(items, page, pageSize, total);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OpenSearch ticket query failed; using PostgreSQL search fallback");
            return await SearchPostgresAsync(organizationId, query, page, pageSize, filters, cancellationToken);
        }
    }

    private async Task<PagedResult<TicketDto>> SearchPostgresAsync(Guid organizationId, string query, int page, int pageSize, TicketSearchFilters filters, CancellationToken ct)
    {
        var term = query.Trim().ToLowerInvariant();
        var source = _db.Tickets.AsNoTracking().Where(t => t.OrganizationId == organizationId &&
            (t.Subject.ToLower().Contains(term) || t.Description.ToLower().Contains(term) || t.Customer!.Name.ToLower().Contains(term) ||
               t.Customer.Email.ToLower().Contains(term) || t.Messages.Any(m => m.Body.ToLower().Contains(term))));
        if (Enum.TryParse<TicketStatus>(filters.Status, true, out var status)) source = source.Where(t => t.Status == status);
        if (Enum.TryParse<TicketPriority>(filters.Priority, true, out var priority)) source = source.Where(t => t.Priority == priority);
        if (filters.AssignedAgentId.HasValue) source = source.Where(t => t.AssignedAgentId == filters.AssignedAgentId.Value);
        var total = await source.CountAsync(ct);
        var items = await source.Include(t => t.Customer).Include(t => t.AssignedAgent).Include(t => t.AssignedTeam)
            .OrderByDescending(t => t.UpdatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(t => new TicketDto(t.Id, t.TicketNumber, t.OrganizationId, t.CustomerId,
                t.Customer!.Name, t.Customer.Email, t.AssignedAgentId, t.AssignedAgent!.FullName,
                t.AssignedTeamId, t.AssignedTeam!.Name, t.Subject, t.Description, t.Status, t.Priority,
                t.FirstResponseDeadline, t.ResolutionDeadline, t.FirstRespondedAt, t.ResolvedAt, t.CreatedAt, t.UpdatedAt) { Version = t.Version, ResolutionSlaPausedAt = t.ResolutionSlaPausedAt })
            .ToListAsync(ct);
        return PagedResult<TicketDto>.Create(items, page, pageSize, total);
    }
}
