using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SignalDesk.Application.Common.Interfaces;
using StackExchange.Redis;

namespace SignalDesk.Infrastructure.Security;

public sealed class RedisLoginLockoutService : ILoginLockoutService, IDisposable
{
    private const int MaxFailures = 5;
    private static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(15);

    private readonly ILogger<RedisLoginLockoutService> _logger;
    private readonly bool _requireRedis;
    private readonly Lazy<ConnectionMultiplexer?> _lazyConnection;
    private readonly ConcurrentDictionary<string, (int Count, DateTimeOffset Expiry)> _memoryFallback = new();

    public RedisLoginLockoutService(IConfiguration configuration, ILogger<RedisLoginLockoutService> logger, bool requireRedis = false)
    {
        _logger = logger;
        _requireRedis = requireRedis;
        _lazyConnection = new Lazy<ConnectionMultiplexer?>(() =>
        {
            var connectionString = configuration.GetConnectionString("Redis");
            if (string.IsNullOrWhiteSpace(connectionString)) return null;
            try
            {
                var options = ConfigurationOptions.Parse(connectionString);
                options.AbortOnConnectFail = false;
                options.ConnectTimeout = 2000;
                return ConnectionMultiplexer.Connect(options);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to initialize Redis connection for LoginLockoutService; falling back to memory.");
                return null;
            }
        });
    }

    public async Task<bool> IsLockedOutAsync(Guid organizationId, string subjectKey, CancellationToken cancellationToken = default)
    {
        var key = BuildKey(organizationId, subjectKey);
        try
        {
            var multiplexer = _lazyConnection.Value;
            if (multiplexer is not null && multiplexer.IsConnected)
            {
                var db = multiplexer.GetDatabase();
                var countVal = await db.StringGetAsync(key);
                if (countVal.HasValue && int.TryParse((string?)countVal, out var count))
                {
                    return count >= MaxFailures;
                }
                return false;
            }
            if (_requireRedis)
                throw new InvalidOperationException("Redis is required for distributed login lockout but is unavailable.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis error checking lockout for {Key}; checking fallback", key);
            if (_requireRedis)
                throw new InvalidOperationException("Redis is required for distributed login lockout but is unavailable.", ex);
        }

        // Memory fallback
        if (_memoryFallback.TryGetValue(key, out var entry))
        {
            if (entry.Expiry > DateTimeOffset.UtcNow)
                return entry.Count >= MaxFailures;
            _memoryFallback.TryRemove(key, out _);
        }

        return false;
    }

    public async Task<int> RecordFailedAttemptAsync(Guid organizationId, string subjectKey, CancellationToken cancellationToken = default)
    {
        var key = BuildKey(organizationId, subjectKey);
        try
        {
            var multiplexer = _lazyConnection.Value;
            if (multiplexer is not null && multiplexer.IsConnected)
            {
                var db = multiplexer.GetDatabase();
                var count = (int)await db.StringIncrementAsync(key);
                if (count == 1)
                {
                    await db.KeyExpireAsync(key, LockoutWindow);
                }
                return count;
            }
            if (_requireRedis)
                throw new InvalidOperationException("Redis is required for distributed login lockout but is unavailable.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis error recording failed attempt for {Key}; updating memory fallback", key);
            if (_requireRedis)
                throw new InvalidOperationException("Redis is required for distributed login lockout but is unavailable.", ex);
        }

        // Memory fallback
        var updated = _memoryFallback.AddOrUpdate(
            key,
            _ => (1, DateTimeOffset.UtcNow.Add(LockoutWindow)),
            (_, existing) => existing.Expiry > DateTimeOffset.UtcNow
                ? (existing.Count + 1, existing.Expiry)
                : (1, DateTimeOffset.UtcNow.Add(LockoutWindow)));

        return updated.Count;
    }

    public async Task ResetAttemptsAsync(Guid organizationId, string subjectKey, CancellationToken cancellationToken = default)
    {
        var key = BuildKey(organizationId, subjectKey);
        try
        {
            var multiplexer = _lazyConnection.Value;
            if (multiplexer is not null && multiplexer.IsConnected)
            {
                var db = multiplexer.GetDatabase();
                await db.KeyDeleteAsync(key);
            }
            else if (_requireRedis)
            {
                throw new InvalidOperationException("Redis is required for distributed login lockout but is unavailable.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis error resetting attempts for {Key}", key);
            if (_requireRedis)
                throw new InvalidOperationException("Redis is required for distributed login lockout but is unavailable.", ex);
        }

        _memoryFallback.TryRemove(key, out _);
    }

    private static string BuildKey(Guid organizationId, string subjectKey) =>
        $"lockout:{organizationId:N}:{subjectKey}";

    public void Dispose()
    {
        if (_lazyConnection.IsValueCreated && _lazyConnection.Value is not null)
        {
            _lazyConnection.Value.Dispose();
        }
    }
}
