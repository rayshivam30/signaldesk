namespace SignalDesk.Application.Features.Customers.DTOs;

public record CustomerDto(
    Guid Id,
    Guid OrganizationId,
    string Email,
    string Name,
    string Company,
    string Tier,
    DateTimeOffset CreatedAt
);
