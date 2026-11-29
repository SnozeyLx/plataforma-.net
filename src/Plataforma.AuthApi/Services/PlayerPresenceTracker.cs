using System.Collections.Concurrent;

namespace Plataforma.AuthApi.Services;

/// <summary>
/// Tracks connected real-time clients to expose lightweight online presence across friends and profiles.
/// </summary>
public interface IPlayerPresenceTracker
{
    void Connect(Guid userId, string connectionId);

    void Disconnect(Guid userId, string connectionId);

    bool IsOnline(Guid userId);

    IReadOnlySet<Guid> GetOnlineUsers(IEnumerable<Guid> userIds);
}

/// <summary>
/// Thread-safe in-memory tracker keyed by user identifier and SignalR connection identifier.
/// </summary>
public sealed class PlayerPresenceTracker : IPlayerPresenceTracker
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> _connections = new();

    public void Connect(Guid userId, string connectionId)
    {
        var userConnections = _connections.GetOrAdd(userId, _ => new ConcurrentDictionary<string, byte>());
        userConnections[connectionId] = 0;
    }

    public void Disconnect(Guid userId, string connectionId)
    {
        if (!_connections.TryGetValue(userId, out var userConnections))
        {
            return;
        }

        userConnections.TryRemove(connectionId, out _);
        if (userConnections.IsEmpty)
        {
            _connections.TryRemove(new KeyValuePair<Guid, ConcurrentDictionary<string, byte>>(userId, userConnections));
        }
    }

    public bool IsOnline(Guid userId) =>
        _connections.TryGetValue(userId, out var userConnections) && !userConnections.IsEmpty;

    public IReadOnlySet<Guid> GetOnlineUsers(IEnumerable<Guid> userIds)
    {
        var result = new HashSet<Guid>();
        foreach (var userId in userIds)
        {
            if (IsOnline(userId))
            {
                result.Add(userId);
            }
        }

        return result;
    }
}
