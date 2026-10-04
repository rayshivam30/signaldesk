using SignalDesk.Domain.Common;

namespace SignalDesk.Domain.Entities;

public sealed class RefreshToken : BaseEntity, ITenantScoped
{
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RevokedAt { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string CreatedByIp { get; set; } = string.Empty;
    public string? RevokedByIp { get; set; }
    public uint Version { get; set; }
    public User? User { get; set; }
}
