using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Infrastructure.Sla;

public sealed class ConfiguredSlaPolicyService(
    IApplicationDbContext db,
    ITenantContext tenantContext,
    IOptions<SlaPolicyOptions> options) : ISlaPolicyService
{
    public async Task<(DateTimeOffset FirstResponseDeadline, DateTimeOffset ResolutionDeadline)> GetDeadlinesAsync(
        Guid organizationId, TicketPriority priority, string customerTier, DateTimeOffset createdAt,
        CancellationToken cancellationToken = default)
    {
        var policy = await db.SlaPolicies.AsNoTracking()
            .FirstOrDefaultAsync(x => x.OrganizationId == organizationId &&
                x.CustomerTier == customerTier && x.Priority == priority, cancellationToken);
        var target = policy is null ? GetDefaultTarget(customerTier, priority) :
            new SlaTargetOptions(policy.FirstResponseMinutes, policy.ResolutionMinutes);
        ValidateTarget(target);
        return (createdAt.AddMinutes(target.FirstResponseMinutes), createdAt.AddMinutes(target.ResolutionMinutes));
    }

    public async Task<IReadOnlyList<SlaPolicyDto>> GetPoliciesAsync(CancellationToken cancellationToken = default)
    {
        var configured = options.Value.Targets
            .Select(entry => (Parts: entry.Key.Split(':', 2), Target: entry.Value))
            .Where(entry => entry.Parts.Length == 2 && Enum.TryParse<TicketPriority>(entry.Parts[1], true, out _))
            .Select(entry => new SlaPolicyDto(entry.Parts[0],
                Enum.Parse<TicketPriority>(entry.Parts[1], true),
                entry.Target.FirstResponseMinutes, entry.Target.ResolutionMinutes))
            .ToDictionary(policy => (policy.CustomerTier.ToUpperInvariant(), policy.Priority));

        var organizationPolicies = await db.SlaPolicies.AsNoTracking()
            .ToListAsync(cancellationToken);
        foreach (var policy in organizationPolicies)
            configured[(policy.CustomerTier.ToUpperInvariant(), policy.Priority)] = new SlaPolicyDto(
                policy.CustomerTier, policy.Priority, policy.FirstResponseMinutes, policy.ResolutionMinutes);
        return configured.Values.OrderBy(policy => policy.CustomerTier).ThenBy(policy => policy.Priority).ToArray();
    }

    public async Task SavePolicyAsync(SlaPolicyDto policy, CancellationToken cancellationToken = default)
    {
        var organizationId = tenantContext.OrganizationId
            ?? throw new InvalidOperationException("A tenant context is required to update an SLA policy.");
        if (policy.CustomerTier is not ("Standard" or "Premium" or "Enterprise"))
            throw new ArgumentException("Customer tier must be Standard, Premium, or Enterprise.", nameof(policy));
        ValidateTarget(new SlaTargetOptions(policy.FirstResponseMinutes, policy.ResolutionMinutes));

        var existing = await db.SlaPolicies.FirstOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.CustomerTier == policy.CustomerTier && x.Priority == policy.Priority,
            cancellationToken);
        if (existing is null)
        {
            db.SlaPolicies.Add(new SlaPolicy
            {
                OrganizationId = organizationId,
                CustomerTier = policy.CustomerTier,
                Priority = policy.Priority,
                FirstResponseMinutes = policy.FirstResponseMinutes,
                ResolutionMinutes = policy.ResolutionMinutes
            });
        }
        else
        {
            existing.FirstResponseMinutes = policy.FirstResponseMinutes;
            existing.ResolutionMinutes = policy.ResolutionMinutes;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private SlaTargetOptions GetDefaultTarget(string customerTier, TicketPriority priority)
    {
        if (!options.Value.Targets.TryGetValue($"{customerTier}:{priority}", out var target) &&
            !options.Value.Targets.TryGetValue($"Standard:{priority}", out target))
            throw new InvalidOperationException($"No SLA target configured for tier '{customerTier}' and priority '{priority}'.");
        return target;
    }

    private static void ValidateTarget(SlaTargetOptions target)
    {
        if (target.FirstResponseMinutes <= 0 || target.ResolutionMinutes <= 0 ||
            target.FirstResponseMinutes > 30 * 24 * 60 || target.ResolutionMinutes > 90 * 24 * 60)
            throw new InvalidOperationException("SLA target durations are outside the supported range.");
    }
}
