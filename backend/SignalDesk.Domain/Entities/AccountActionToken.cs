using SignalDesk.Domain.Common;

namespace SignalDesk.Domain.Entities;

public sealed class AccountActionToken : BaseEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    public string Purpose { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
