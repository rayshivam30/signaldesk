using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Tickets.DTOs;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Features.Tickets.Queries;

// ---------------------
// Query Definition
// ---------------------
public record GetTicketMessagesQuery(Guid TicketId) : IRequest<IReadOnlyList<TicketMessageDto>>;

// ---------------------
// Handler
// ---------------------
public class GetTicketMessagesQueryHandler : IRequestHandler<GetTicketMessagesQuery, IReadOnlyList<TicketMessageDto>>
{
    private readonly IApplicationDbContext _db;

    public GetTicketMessagesQueryHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<TicketMessageDto>> Handle(GetTicketMessagesQuery request, CancellationToken cancellationToken)
    {
        var ticketExists = await _db.Tickets
            .AsNoTracking()
            .AnyAsync(t => t.Id == request.TicketId, cancellationToken);

        if (!ticketExists)
            throw new NotFoundException(nameof(Ticket), request.TicketId);

        return await _db.TicketMessages
            .AsNoTracking()
            .Where(m => m.TicketId == request.TicketId)
            .OrderBy(m => m.CreatedAt)
            .Select(m => new TicketMessageDto(
                m.Id,
                m.TicketId,
                m.SenderUserId,
                m.SenderType,
                m.MessageType,
                m.IsCustomerVisible,
                m.Body,
                m.CreatedAt
            ))
            .ToListAsync(cancellationToken);
    }
}
