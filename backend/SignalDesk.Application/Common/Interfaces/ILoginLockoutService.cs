namespace SignalDesk.Application.Common.Interfaces;

public interface ILoginLockoutService
{
    Task<bool> IsLockedOutAsync(Guid organizationId, string subjectKey, CancellationToken cancellationToken = default);
    Task<int> RecordFailedAttemptAsync(Guid organizationId, string subjectKey, CancellationToken cancellationToken = default);
    Task ResetAttemptsAsync(Guid organizationId, string subjectKey, CancellationToken cancellationToken = default);
}
