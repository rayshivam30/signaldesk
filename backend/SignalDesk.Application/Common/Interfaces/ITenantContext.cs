namespace SignalDesk.Application.Common.Interfaces;

public interface ITenantContext
{
    Guid? OrganizationId { get; }
    void SetTenant(Guid organizationId);
}
