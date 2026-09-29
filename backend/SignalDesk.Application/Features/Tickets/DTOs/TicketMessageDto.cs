using SignalDesk.Domain.Enums;

namespace SignalDesk.Application.Features.Tickets.DTOs;

public record TicketMessageDto(
    Guid Id,
    Guid TicketId,
    Guid? SenderUserId,
    string SenderType,
    MessageType MessageType,
    bool IsCustomerVisible,
    string Body,
    DateTimeOffset CreatedAt
);
