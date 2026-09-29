using SignalDesk.Application.Common.Interfaces;

namespace SignalDesk.Infrastructure.Persistence;

public class TenantContext : ITenantContext
{
    public Guid? OrganizationId { get; private set; }

    public void SetTenant(Guid organizationId)
    {
        OrganizationId = organizationId;
    }
}
