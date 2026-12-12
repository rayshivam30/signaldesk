using SignalDesk.Domain.Enums;

namespace SignalDesk.Application.Features.Tickets.DTOs;

public record TicketDto(
    Guid Id,
    long TicketNumber,
    Guid OrganizationId,
    Guid CustomerId,
    string CustomerName,
    string CustomerEmail,
    Guid? AssignedAgentId,
    string? AssignedAgentName,
    Guid? AssignedTeamId,
    string? AssignedTeamName,
    string Subject,
    string Description,
    TicketStatus Status,
    TicketPriority Priority,
    DateTimeOffset? FirstResponseDeadline,
    DateTimeOffset? ResolutionDeadline,
    DateTimeOffset? FirstRespondedAt,
    DateTimeOffset? ResolvedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
)
{
    public uint Version { get; init; }
    public DateTimeOffset? ResolutionSlaPausedAt { get; init; }
}
