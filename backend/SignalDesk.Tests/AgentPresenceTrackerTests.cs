using SignalDesk.Api.Hubs;

namespace SignalDesk.Tests;

public sealed class AgentPresenceTrackerTests
{
    [Fact]
    public void PresenceStaysOnlineUntilTheLastConnectionDisconnects()
    {
        var tracker = new AgentPresenceTracker();
        var organizationId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        Assert.True(tracker.Connect(organizationId, userId, "desktop"));
        Assert.False(tracker.Connect(organizationId, userId, "browser"));
        Assert.Contains(userId, tracker.GetOnlineUserIds(organizationId));
        Assert.DoesNotContain(userId, tracker.GetOnlineUserIds(Guid.NewGuid()));
        Assert.False(tracker.Disconnect(organizationId, userId, "desktop"));
        Assert.True(tracker.Disconnect(organizationId, userId, "browser"));
        Assert.DoesNotContain(userId, tracker.GetOnlineUserIds(organizationId));
    }
}
