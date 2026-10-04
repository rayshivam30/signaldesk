using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Tickets.DTOs;

namespace SignalDesk.Application.Common.Interfaces;

public interface ITicketSearchService
{
    Task<PagedResult<TicketDto>> SearchAsync(
        Guid organizationId, string query, int page, int pageSize,
        TicketSearchFilters filters, CancellationToken cancellationToken = default);
}

public sealed record TicketSearchFilters(string? Status, string? Priority, Guid? AssignedAgentId);
