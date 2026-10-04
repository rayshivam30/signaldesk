using SignalDesk.Domain.Enums;

namespace SignalDesk.Application.Features.Users.DTOs;

public record UserDto(
    Guid Id,
    Guid OrganizationId,
    string Email,
    string FullName,
    UserRole Role,
    string Status,
    Guid? TeamId,
    DateTimeOffset CreatedAt);
