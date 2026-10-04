using Microsoft.Extensions.Options;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Infrastructure.Sla;

public sealed class ConfiguredSlaPolicyService(IOptions<SlaPolicyOptions> options) : ISlaPolicyService
{
    public (DateTimeOffset FirstResponseDeadline, DateTimeOffset ResolutionDeadline) GetDeadlines(
        TicketPriority priority,
        string customerTier,
        DateTimeOffset createdAt)
    {
        var targets = options.Value.Targets;
        if (!targets.TryGetValue($"{customerTier}:{priority}", out var target) &&
            !targets.TryGetValue($"Standard:{priority}", out target))
            throw new InvalidOperationException($"No SLA target configured for tier '{customerTier}' and priority '{priority}'.");
        if (target.FirstResponseMinutes <= 0 || target.ResolutionMinutes <= 0)
            throw new InvalidOperationException("SLA targets must be positive durations.");

        return (createdAt.AddMinutes(target.FirstResponseMinutes), createdAt.AddMinutes(target.ResolutionMinutes));
    }
}
