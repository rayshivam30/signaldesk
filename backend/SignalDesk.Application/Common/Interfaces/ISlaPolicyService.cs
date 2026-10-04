using SignalDesk.Domain.Enums;
using SignalDesk.Application.Common.Models;

namespace SignalDesk.Application.Common.Interfaces;

public interface ISlaPolicyService
{
    Task<(DateTimeOffset FirstResponseDeadline, DateTimeOffset ResolutionDeadline)> GetDeadlinesAsync(
        Guid organizationId,
        TicketPriority priority,
        string customerTier,
        DateTimeOffset createdAt,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SlaPolicyDto>> GetPoliciesAsync(CancellationToken cancellationToken = default);

    Task SavePolicyAsync(SlaPolicyDto policy, CancellationToken cancellationToken = default);
}
