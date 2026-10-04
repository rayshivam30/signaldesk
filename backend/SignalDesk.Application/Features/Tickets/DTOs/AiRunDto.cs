namespace SignalDesk.Application.Features.Tickets.DTOs;

public record AiRunDto(
    Guid Id,
    Guid TicketId,
    Guid OrganizationId,
    string RunType,
    string ModelName,
    string ModelVersion,
    string ParsedOutputJson,
    int TokenUsageTotal,
    int LatencyMs,
    string Status,
    string? ErrorMessage,
    DateTimeOffset CreatedAt
);
