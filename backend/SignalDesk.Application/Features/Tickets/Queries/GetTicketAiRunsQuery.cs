using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Tickets.DTOs;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Features.Tickets.Queries;

public record GetTicketAiRunsQuery(Guid TicketId) : IRequest<IReadOnlyList<AiRunDto>>;

public class GetTicketAiRunsQueryHandler : IRequestHandler<GetTicketAiRunsQuery, IReadOnlyList<AiRunDto>>
{
    private readonly IApplicationDbContext _db;

    public GetTicketAiRunsQueryHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<AiRunDto>> Handle(
        GetTicketAiRunsQuery request,
        CancellationToken cancellationToken)
    {
        // Verify ticket exists in tenant
        var ticketExists = await _db.Tickets
            .AnyAsync(t => t.Id == request.TicketId, cancellationToken);

        if (!ticketExists)
            throw new NotFoundException(nameof(Ticket), request.TicketId);

        return await _db.AiRuns
            .AsNoTracking()
            .Where(r => r.TicketId == request.TicketId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new AiRunDto(
                r.Id,
                r.TicketId,
                r.OrganizationId,
                r.RunType,
                r.ModelName,
                r.ModelVersion,
                r.ParsedOutputJson,
                r.TokenUsageTotal,
                r.LatencyMs,
                r.Status,
                r.ErrorMessage,
                r.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}
