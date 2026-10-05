using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SignalDesk.Infrastructure.Security;

namespace SignalDesk.Tests;

public sealed class LoginLockoutServiceTests
{
    [Fact]
    public async Task MemoryFallback_LocksOutAfterFiveFailures()
    {
        var config = new ConfigurationBuilder().Build();
        using var service = new RedisLoginLockoutService(config, NullLogger<RedisLoginLockoutService>.Instance);
        var orgId = Guid.NewGuid();
        var key = "test-hash-1";

        Assert.False(await service.IsLockedOutAsync(orgId, key));

        for (var i = 1; i <= 4; i++)
        {
            var count = await service.RecordFailedAttemptAsync(orgId, key);
            Assert.Equal(i, count);
            Assert.False(await service.IsLockedOutAsync(orgId, key));
        }

        var fifth = await service.RecordFailedAttemptAsync(orgId, key);
        Assert.Equal(5, fifth);
        Assert.True(await service.IsLockedOutAsync(orgId, key));

        await service.ResetAttemptsAsync(orgId, key);
        Assert.False(await service.IsLockedOutAsync(orgId, key));
    }

    [Fact]
    public async Task RequireRedis_FailsClosedWhenDistributedStoreIsMissing()
    {
        var config = new ConfigurationBuilder().Build();
        using var service = new RedisLoginLockoutService(
            config, NullLogger<RedisLoginLockoutService>.Instance, requireRedis: true);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.IsLockedOutAsync(Guid.NewGuid(), "subject"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RecordFailedAttemptAsync(Guid.NewGuid(), "subject"));
    }
}
