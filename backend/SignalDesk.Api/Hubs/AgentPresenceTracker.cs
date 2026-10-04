using System.Collections.Concurrent;

namespace SignalDesk.Api.Hubs;

public sealed class AgentPresenceTracker
{
    private readonly ConcurrentDictionary<(Guid OrganizationId, Guid UserId), ConcurrentDictionary<string, byte>> _connections = new();

    public IReadOnlyCollection<Guid> GetOnlineUserIds(Guid organizationId) => _connections
        .Where(pair => !pair.Value.IsEmpty)
        .Where(pair => pair.Key.OrganizationId == organizationId)
        .Select(pair => pair.Key.UserId)
        .ToArray();

    public bool Connect(Guid organizationId, Guid userId, string connectionId)
    {
        var key = (organizationId, userId);
        var connections = _connections.GetOrAdd(key, _ => new ConcurrentDictionary<string, byte>());
        connections.TryAdd(connectionId, 0);
        return connections.Count == 1;
    }

    public bool Disconnect(Guid organizationId, Guid userId, string connectionId)
    {
        var key = (organizationId, userId);
        if (!_connections.TryGetValue(key, out var connections)) return false;
        connections.TryRemove(connectionId, out _);
        if (!connections.IsEmpty) return false;
        return ((ICollection<KeyValuePair<(Guid OrganizationId, Guid UserId), ConcurrentDictionary<string, byte>>>)_connections)
            .Remove(new KeyValuePair<(Guid OrganizationId, Guid UserId), ConcurrentDictionary<string, byte>>(key, connections));
    }
}
