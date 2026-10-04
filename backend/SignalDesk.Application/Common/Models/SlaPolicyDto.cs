using SignalDesk.Domain.Enums;

namespace SignalDesk.Application.Common.Models;

public sealed record SlaPolicyDto(string CustomerTier, TicketPriority Priority,
    int FirstResponseMinutes, int ResolutionMinutes);
