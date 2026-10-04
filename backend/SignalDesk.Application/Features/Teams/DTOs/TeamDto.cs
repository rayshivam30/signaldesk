namespace SignalDesk.Application.Features.Teams.DTOs;

public record TeamDto(
    Guid Id,
    Guid OrganizationId,
    string Name,
    string Description,
    DateTimeOffset CreatedAt
);
