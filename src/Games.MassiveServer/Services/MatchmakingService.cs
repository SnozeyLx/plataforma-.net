using System.Security.Cryptography;
using Games.MassiveServer.Configuration;
using Games.MassiveServer.Contracts;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Games.MassiveServer.Services;

/// <summary>Provides single-process matchmaking and validates allocated UDP connection tickets.</summary>
public sealed class MatchmakingService(
    IOptions<MatchmakingOptions> matchmakingOptions,
    IOptions<GameServerOptions> gameServerOptions,
    TimeProvider timeProvider) : IMatchmakingService
{
    private static readonly TimeSpan TicketRetention = TimeSpan.FromMinutes(10);
    private const long HandshakeTimestampToleranceMs = 60_000;
    private readonly object _sync = new();
    private readonly MatchmakingOptions _matchmakingOptions = matchmakingOptions.Value;
    private readonly GameServerOptions _gameServerOptions = gameServerOptions.Value;
    private readonly Dictionary<Guid, QueueTicket> _tickets = [];
    private readonly Dictionary<string, QueueTicket> _connectionTickets = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, Match> _matches = [];
    private readonly Dictionary<Guid, Match> _lobbyMatches = [];
    private readonly List<Guid> _queue = [];

    /// <inheritdoc />
    public MatchmakingTicketResponse Enqueue(Guid userId, string? playerName = null)
    {
        lock (_sync)
        {
            var activeTicket = _tickets.Values.FirstOrDefault(ticket =>
                ticket.UserId == userId
                && ticket.Status is TicketStatus.Queued or TicketStatus.Ready or TicketStatus.Connected);
            if (activeTicket is not null)
            {
                return ToResponse(activeTicket);
            }

            var now = timeProvider.GetUtcNow();
            var ticket = new QueueTicket(
                userId,
                Guid.NewGuid(),
                now,
                playerName,
                _matchmakingOptions.GameCode,
                null,
                false,
                false);
            _tickets.Add(ticket.TicketId, ticket);

            if (_matchmakingOptions.PersistentWorld)
            {
                var match = _matches.Values.FirstOrDefault(candidate =>
                    candidate.LobbyId is null
                    && string.Equals(candidate.GameCode, _matchmakingOptions.GameCode, StringComparison.Ordinal)
                    && candidate.UserIds.Count < _matchmakingOptions.MaxPlayers);
                if (match is null)
                {
                    match = new Match(Guid.NewGuid(), _matchmakingOptions.GameCode, null, allowBots: false);
                    _matches.Add(match.MatchId, match);
                }

                AssignTicketToMatch(ticket, match, now);
                return ToResponse(ticket);
            }

            _queue.Add(ticket.TicketId);
            return ToResponse(ticket);
        }
    }

    /// <inheritdoc />
    public MatchmakingTicketResponse? EnqueueForLobby(
        Guid userId,
        string? playerName,
        Guid lobbyId,
        string gameCode,
        bool isSpectator,
        bool allowBots = false,
        long startingCoins = TableGameSupport.PracticeCoins)
    {
        lock (_sync)
        {
            var activeTicket = _tickets.Values.FirstOrDefault(ticket =>
                ticket.UserId == userId
                && ticket.Status is TicketStatus.Queued or TicketStatus.Ready or TicketStatus.Connected);
            if (activeTicket is not null)
            {
                return activeTicket.LobbyId == lobbyId ? ToResponse(activeTicket) : null;
            }

            var normalizedGameCode = gameCode.Trim();
            if (normalizedGameCode.Length == 0)
            {
                return null;
            }

            if (!_lobbyMatches.TryGetValue(lobbyId, out var match)
                || !string.Equals(match.GameCode, normalizedGameCode, StringComparison.Ordinal))
            {
                match = new Match(Guid.NewGuid(), normalizedGameCode, lobbyId, allowBots);
                _matches.Add(match.MatchId, match);
                _lobbyMatches[lobbyId] = match;
            }
            else if (!allowBots)
            {
                // The room switched to a coin-backed table without bots.
                match.AllowBots = false;
            }

            var ticket = new QueueTicket(
                userId,
                Guid.NewGuid(),
                timeProvider.GetUtcNow(),
                playerName,
                normalizedGameCode,
                lobbyId,
                isSpectator,
                match.AllowBots,
                Math.Max(0, startingCoins));
            _tickets.Add(ticket.TicketId, ticket);
            AssignTicketToMatch(ticket, match, timeProvider.GetUtcNow());
            return ToResponse(ticket);
        }
    }

    /// <inheritdoc />
    public MatchmakingTicketResponse? GetTicket(Guid userId, Guid ticketId)
    {
        lock (_sync)
        {
            return _tickets.TryGetValue(ticketId, out var ticket) && ticket.UserId == userId
                ? ToResponse(ticket)
                : null;
        }
    }

    /// <inheritdoc />
    public bool Cancel(Guid userId, Guid ticketId)
    {
        lock (_sync)
        {
            if (!_tickets.TryGetValue(ticketId, out var ticket) || ticket.UserId != userId)
            {
                return false;
            }

            if (ticket.Status == TicketStatus.Queued)
            {
                _queue.Remove(ticketId);
                ticket.Status = TicketStatus.Cancelled;
                return true;
            }

            if (ticket.Status != TicketStatus.Ready || ticket.ConnectionTicket is null)
            {
                return false;
            }

            _connectionTickets.Remove(ticket.ConnectionTicket);
            if (ticket.MatchId is Guid matchId && _matches.TryGetValue(matchId, out var match))
            {
                match.UserIds.Remove(userId);
                match.Tickets.Remove(userId);
                if (match.UserIds.Count == 0)
                {
                    if (match.LobbyId is Guid lobbyId)
                    {
                        match.EmptySinceAt = timeProvider.GetUtcNow();
                    }
                    else
                    {
                        _matches.Remove(matchId);
                    }
                }
            }

            ticket.ConnectionTicket = null;
            ticket.UdpSessionKey = null;
            ticket.Status = TicketStatus.Cancelled;
            return true;
        }
    }

    /// <inheritdoc />
    public void ProcessQueue()
    {
        lock (_sync)
        {
            var now = timeProvider.GetUtcNow();
            ExpireTickets(now);

            var waitingTickets = _queue
                .Select(ticketId => _tickets[ticketId])
                .Where(ticket => ticket.Status == TicketStatus.Queued)
                .ToArray();

            while (waitingTickets.Length >= _matchmakingOptions.MinPlayers)
            {
                var matchStartTime = waitingTickets[0].CreatedAt.AddSeconds(
                    _matchmakingOptions.MatchStartDelaySeconds);
                if (matchStartTime > now)
                {
                    break;
                }

                var matchTickets = waitingTickets
                    .Take(_matchmakingOptions.MaxPlayers)
                    .ToArray();
                if (matchTickets.Length < _matchmakingOptions.MinPlayers)
                {
                    break;
                }

                var match = new Match(Guid.NewGuid(), _matchmakingOptions.GameCode, null, allowBots: false);
                _matches.Add(match.MatchId, match);
                foreach (var ticket in matchTickets)
                {
                    AssignTicketToMatch(ticket, match, now);
                    _queue.Remove(ticket.TicketId);
                }

                waitingTickets = waitingTickets.Skip(matchTickets.Length).ToArray();
            }

            foreach (var ticket in _queue
                .Select(ticketId => _tickets[ticketId])
                .Where(ticket => ticket.Status == TicketStatus.Queued)
                .ToArray())
            {
                if (ticket.CreatedAt.AddSeconds(_matchmakingOptions.QueueTimeoutSeconds) <= now)
                {
                    ticket.Status = TicketStatus.Expired;
                    _queue.Remove(ticket.TicketId);
                }
            }

            foreach (var ticketId in _tickets.Values
                .Where(ticket =>
                    (ticket.Status is TicketStatus.Completed or TicketStatus.Cancelled or TicketStatus.Expired)
                    && ticket.CreatedAt.Add(TicketRetention) <= now)
                .Select(ticket => ticket.TicketId)
                .ToArray())
            {
                _tickets.Remove(ticketId);
            }

            foreach (var match in _lobbyMatches.Values
                .Where(match =>
                    match.UserIds.Count == 0
                    && match.EmptySinceAt is DateTimeOffset emptySince
                    && emptySince.AddMinutes(1) <= now)
                .ToArray())
            {
                if (match.LobbyId is Guid lobbyId)
                {
                    _lobbyMatches.Remove(lobbyId);
                }
                _matches.Remove(match.MatchId);
            }
        }
    }

    /// <inheritdoc />
    public bool TryConsumeConnectionTicket(string ticket, out PlayerConnection connection)
    {
        lock (_sync)
        {
            if (_connectionTickets.Remove(ticket, out var queueTicket)
                && queueTicket.Status == TicketStatus.Ready
                && queueTicket.ConnectionExpiresAt > timeProvider.GetUtcNow()
                && queueTicket.MatchId is Guid matchId
                && _matches.TryGetValue(matchId, out var match)
                && match.UserIds.Contains(queueTicket.UserId)
                && match.ConnectedUserIds.Add(queueTicket.UserId))
            {
                queueTicket.ConnectionTicket = null;
                queueTicket.Status = TicketStatus.Connected;
                connection = new PlayerConnection(
                    queueTicket.UserId,
                    matchId,
                    queueTicket.PlayerName,
                    queueTicket.UdpSessionKey,
                    queueTicket.LobbyId,
                    queueTicket.GameCode,
                    queueTicket.IsSpectator,
                    queueTicket.AllowBots,
                    queueTicket.StartingCoins);
                return true;
            }

            connection = default!;
            return false;
        }
    }

    /// <inheritdoc />
    public bool TryConsumeSecureConnectionTicket(
        Guid ticketId,
        long timestampUnixMs,
        ReadOnlySpan<byte> hmacSha256,
        out PlayerConnection connection)
    {
        lock (_sync)
        {
            var now = timeProvider.GetUtcNow();
            if (Math.Abs(now.ToUnixTimeMilliseconds() - timestampUnixMs) > HandshakeTimestampToleranceMs)
            {
                connection = default!;
                return false;
            }

            if (_tickets.TryGetValue(ticketId, out var queueTicket)
                && queueTicket.Status == TicketStatus.Ready
                && queueTicket.ConnectionExpiresAt > now
                && queueTicket.UdpSessionKey is not null
                && UdpPacketCipher.VerifyHandshakeMac(queueTicket.UdpSessionKey, ticketId, timestampUnixMs, hmacSha256)
                && queueTicket.MatchId is Guid matchId
                && _matches.TryGetValue(matchId, out var match)
                && match.UserIds.Contains(queueTicket.UserId)
                && match.ConnectedUserIds.Add(queueTicket.UserId))
            {
                if (queueTicket.ConnectionTicket is not null)
                {
                    _connectionTickets.Remove(queueTicket.ConnectionTicket);
                    queueTicket.ConnectionTicket = null;
                }

                queueTicket.Status = TicketStatus.Connected;
                connection = new PlayerConnection(
                    queueTicket.UserId,
                    matchId,
                    queueTicket.PlayerName,
                    queueTicket.UdpSessionKey,
                    queueTicket.LobbyId,
                    queueTicket.GameCode,
                    queueTicket.IsSpectator,
                    queueTicket.AllowBots,
                    queueTicket.StartingCoins);
                return true;
            }

            connection = default!;
            return false;
        }
    }

    /// <inheritdoc />
    public void PlayerDisconnected(PlayerConnection connection)
    {
        lock (_sync)
        {
            if (_matches.TryGetValue(connection.MatchId, out var match))
            {
                match.ConnectedUserIds.Remove(connection.UserId);
                match.UserIds.Remove(connection.UserId);
                if (match.Tickets.TryGetValue(connection.UserId, out var ticket))
                {
                    ticket.Status = TicketStatus.Completed;
                    ticket.UdpSessionKey = null;
                    match.Tickets.Remove(connection.UserId);
                }

                if (match.UserIds.Count == 0 && match.LobbyId is null)
                {
                    _matches.Remove(connection.MatchId);
                }
                else if (match.UserIds.Count == 0)
                {
                    match.EmptySinceAt = timeProvider.GetUtcNow();
                }
            }
        }
    }

    private void ExpireTickets(DateTimeOffset now)
    {
        foreach (var ticket in _tickets.Values.Where(ticket =>
            ticket.Status == TicketStatus.Ready && ticket.ConnectionExpiresAt <= now))
        {
            if (ticket.ConnectionTicket is not null)
            {
                _connectionTickets.Remove(ticket.ConnectionTicket);
                ticket.ConnectionTicket = null;
            }

            ticket.UdpSessionKey = null;

            if (ticket.MatchId is Guid matchId && _matches.TryGetValue(matchId, out var match))
            {
                match.UserIds.Remove(ticket.UserId);
                match.Tickets.Remove(ticket.UserId);
                if (match.UserIds.Count == 0 && match.LobbyId is not null)
                {
                    match.EmptySinceAt ??= now;
                }
            }

            ticket.Status = TicketStatus.Expired;
        }

        foreach (var matchId in _matches
            .Where(entry => entry.Value.UserIds.Count == 0 && entry.Value.LobbyId is null)
            .Select(entry => entry.Key)
            .ToArray())
        {
            _matches.Remove(matchId);
        }
    }

    private MatchmakingTicketResponse ToResponse(QueueTicket ticket) =>
        new(
            ticket.TicketId,
            ticket.GameCode,
            ticket.Status.ToString().ToLowerInvariant(),
            ticket.CreatedAt,
            ticket.MatchId,
            ticket.Status == TicketStatus.Ready ? _gameServerOptions.PublicAddress : null,
            ticket.Status == TicketStatus.Ready ? _gameServerOptions.UdpPort : null,
            ticket.Status == TicketStatus.Ready ? ticket.ConnectionTicket : null,
            ticket.Status == TicketStatus.Ready && ticket.UdpSessionKey is not null
                ? Convert.ToBase64String(ticket.UdpSessionKey)
                : null,
            ticket.Status == TicketStatus.Ready
                && _gameServerOptions.EnableWebSocketTransport
                && !string.IsNullOrWhiteSpace(_gameServerOptions.PublicWebSocketUrl)
                ? _gameServerOptions.PublicWebSocketUrl.Trim()
                : null,
            ticket.LobbyId,
            ticket.LobbyId is null ? null : ticket.IsSpectator ? "spectator" : "player",
            ticket.AllowBots);

    private void AssignTicketToMatch(QueueTicket ticket, Match match, DateTimeOffset now)
    {
        ticket.Status = TicketStatus.Ready;
        ticket.MatchId = match.MatchId;
        ticket.ConnectionTicket = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        ticket.UdpSessionKey = RandomNumberGenerator.GetBytes(UdpPacketCipher.KeySizeBytes);
        ticket.ConnectionExpiresAt = now.AddSeconds(
            _matchmakingOptions.ConnectionTicketLifetimeSeconds);
        ticket.AllowBots = match.AllowBots;
        match.UserIds.Add(ticket.UserId);
        match.Tickets.Add(ticket.UserId, ticket);
        match.EmptySinceAt = null;
        _connectionTickets.Add(ticket.ConnectionTicket, ticket);
    }

    private sealed class QueueTicket(
        Guid userId,
        Guid ticketId,
        DateTimeOffset createdAt,
        string? playerName,
        string gameCode,
        Guid? lobbyId,
        bool isSpectator,
        bool allowBots,
        long startingCoins = TableGameSupport.PracticeCoins)
    {
        public Guid UserId { get; } = userId;

        public Guid TicketId { get; } = ticketId;

        public DateTimeOffset CreatedAt { get; } = createdAt;

        public string? PlayerName { get; } = playerName;

        public string GameCode { get; } = gameCode;

        public Guid? LobbyId { get; } = lobbyId;

        public bool IsSpectator { get; } = isSpectator;

        public bool AllowBots { get; set; } = allowBots;

        public long StartingCoins { get; } = startingCoins;

        public TicketStatus Status { get; set; } = TicketStatus.Queued;

        public Guid? MatchId { get; set; }

        public string? ConnectionTicket { get; set; }

        public byte[]? UdpSessionKey { get; set; }

        public DateTimeOffset ConnectionExpiresAt { get; set; }
    }

    private sealed class Match(Guid matchId, string gameCode, Guid? lobbyId, bool allowBots)
    {
        public Guid MatchId { get; } = matchId;

        public string GameCode { get; } = gameCode;

        public Guid? LobbyId { get; } = lobbyId;

        public bool AllowBots { get; set; } = allowBots;

        public DateTimeOffset? EmptySinceAt { get; set; }

        public HashSet<Guid> UserIds { get; } = [];

        public HashSet<Guid> ConnectedUserIds { get; } = [];

        public Dictionary<Guid, QueueTicket> Tickets { get; } = [];
    }

    private enum TicketStatus
    {
        Queued,
        Ready,
        Connected,
        Completed,
        Cancelled,
        Expired
    }
}
