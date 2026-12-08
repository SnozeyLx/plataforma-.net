using System.Security.Cryptography;
using System.Text;
using Games.MassiveServer.Contracts;

namespace Games.MassiveServer.Services;

public sealed class CoopLobbyService(TimeProvider timeProvider) : ICoopLobbyService
{
    public const int PlayerCapacity = 9;
    public const int SpectatorCapacity = 18;

    private static readonly TimeSpan MemberLease = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan EmptyLobbyLifetime = TimeSpan.FromMinutes(3);
    private const int PasswordIterationCount = 120_000;
    private const int PasswordSaltSize = 16;
    private const int PasswordHashSize = 32;
    private const int MaximumActiveLobbies = 500;
    private readonly object _sync = new();
    private readonly Dictionary<Guid, Lobby> _lobbies = [];

    public CoopLobbyOperationResult Create(
        Guid userId,
        string? playerName,
        string? lobbyName,
        bool isPrivate = false,
        string? password = null,
        string? gameMode = "poker",
        bool allowBots = false,
        bool chipTable = false,
        long roundStake = 0,
        string? scenery = null)
    {
        var normalizedLobbyName = NormalizeLobbyName(lobbyName);
        if (normalizedLobbyName is null)
        {
            return new CoopLobbyOperationResult(CoopLobbyOperationStatus.InvalidName);
        }

        var spec = NormalizeGameMode(gameMode);
        if (spec is null || (chipTable && spec.GameKind > CardGameModeCatalog.ShortDeck.GameKind))
        {
            return new CoopLobbyOperationResult(CoopLobbyOperationStatus.UnsupportedGameMode);
        }

        if (!TryCreatePasswordHash(isPrivate, password, out var passwordSalt, out var passwordHash))
        {
            return new CoopLobbyOperationResult(CoopLobbyOperationStatus.InvalidPassword);
        }

        lock (_sync)
        {
            var now = timeProvider.GetUtcNow();
            RemoveExpiredMembers(now);
            if (!chipTable && FindMembership(userId) is not null)
            {
                return new CoopLobbyOperationResult(CoopLobbyOperationStatus.AlreadyInLobby);
            }

            if (_lobbies.Count >= MaximumActiveLobbies)
            {
                return new CoopLobbyOperationResult(CoopLobbyOperationStatus.ServiceCapacityReached);
            }

            var lobby = new Lobby(
                Guid.NewGuid(),
                normalizedLobbyName,
                spec.Code,
                spec.MaxSeats,
                isPrivate,
                allowBots && !chipTable,
                passwordSalt,
                passwordHash,
                now)
            {
                IsChipTable = chipTable,
                RoundStake = spec.Code == CardGameModeCatalog.Ultima.Code ? UltimaTableEngine.NormalizeStake(roundStake)
                    : spec.Code == CardGameModeCatalog.Buraco.Code ? BuracoTableEngine.NormalizeStake(roundStake)
                    : 0,
                Scenery = RoomSceneries.Normalize(scenery)
            };
            lobby.HostUserId = userId;
            lobby.HostName = NormalizePlayerName(playerName);

            // Staff open chip tables for others: the creator does not take a place in the room.
            if (chipTable)
            {
                lobby.EmptySinceAt = now;
            }
            else
            {
                lobby.Members.Add(userId, new Member(
                    userId,
                    lobby.HostName,
                    CoopLobbyRole.Player,
                    now,
                    now));
            }

            _lobbies.Add(lobby.LobbyId, lobby);

            return new CoopLobbyOperationResult(
                CoopLobbyOperationStatus.Success,
                ToResponse(lobby, userId));
        }
    }

    public IReadOnlyList<CoopLobbySummaryResponse> List()
    {
        lock (_sync)
        {
            RemoveExpiredMembers(timeProvider.GetUtcNow());
            return _lobbies.Values
                .OrderByDescending(lobby => lobby.CreatedAt)
                .Select(ToSummary)
                .ToArray();
        }
    }

    public CoopLobbyResponse? Get(Guid lobbyId, Guid userId)
    {
        lock (_sync)
        {
            RemoveExpiredMembers(timeProvider.GetUtcNow());
            return _lobbies.TryGetValue(lobbyId, out var lobby)
                ? ToResponse(lobby, userId)
                : null;
        }
    }

    public CoopLobbyOperationResult Join(
        Guid lobbyId,
        Guid userId,
        string? playerName,
        CoopLobbyRole role,
        string? password = null)
    {
        Lobby? requestedLobby;
        lock (_sync)
        {
            RemoveExpiredMembers(timeProvider.GetUtcNow());
            if (!_lobbies.TryGetValue(lobbyId, out requestedLobby))
            {
                return new CoopLobbyOperationResult(CoopLobbyOperationStatus.NotFound);
            }
        }

        if (requestedLobby is null)
        {
            return new CoopLobbyOperationResult(CoopLobbyOperationStatus.NotFound);
        }

        if (!VerifyPassword(requestedLobby, password))
        {
            return new CoopLobbyOperationResult(CoopLobbyOperationStatus.InvalidPassword);
        }

        lock (_sync)
        {
            var now = timeProvider.GetUtcNow();
            RemoveExpiredMembers(now);
            if (!_lobbies.TryGetValue(lobbyId, out var lobby))
            {
                return new CoopLobbyOperationResult(CoopLobbyOperationStatus.NotFound);
            }

            var existingMembership = FindMembership(userId);
            if (existingMembership is not null && existingMembership.Lobby.LobbyId != lobbyId)
            {
                return new CoopLobbyOperationResult(CoopLobbyOperationStatus.AlreadyInLobby);
            }

            if (lobby.Members.TryGetValue(userId, out var existingMember))
            {
                if (existingMember.Role != role && IsRoleFull(lobby, role))
                {
                    return new CoopLobbyOperationResult(CoopLobbyOperationStatus.RoleCapacityReached);
                }

                existingMember.Role = role;
                existingMember.LastSeenAt = now;
                return new CoopLobbyOperationResult(
                    CoopLobbyOperationStatus.Success,
                    ToResponse(lobby, userId));
            }

            if (IsRoleFull(lobby, role))
            {
                return new CoopLobbyOperationResult(CoopLobbyOperationStatus.RoleCapacityReached);
            }

            lobby.Members.Add(userId, new Member(
                userId,
                NormalizePlayerName(playerName),
                role,
                now,
                now));
            if (lobby.Members.Count == 1)
            {
                lobby.HostUserId = userId;
                lobby.HostName = NormalizePlayerName(playerName);
            }

            lobby.EmptySinceAt = null;

            return new CoopLobbyOperationResult(
                CoopLobbyOperationStatus.Success,
                ToResponse(lobby, userId));
        }
    }

    public bool Leave(Guid lobbyId, Guid userId)
    {
        lock (_sync)
        {
            RemoveExpiredMembers(timeProvider.GetUtcNow());
            if (!_lobbies.TryGetValue(lobbyId, out var lobby) || !lobby.Members.Remove(userId))
            {
                return false;
            }

            if (lobby.Members.Count == 0)
            {
                lobby.EmptySinceAt = timeProvider.GetUtcNow();
                return true;
            }

            if (lobby.HostUserId == userId)
            {
                var nextHost = lobby.Members.Values
                    .OrderBy(member => member.JoinedAt)
                    .First();
                lobby.HostUserId = nextHost.UserId;
                lobby.HostName = nextHost.Name;
            }

            return true;
        }
    }

    public (long RoundStake, string Scenery) GetTableSettings(Guid lobbyId)
    {
        lock (_sync)
        {
            return _lobbies.TryGetValue(lobbyId, out var lobby)
                ? (lobby.RoundStake, lobby.Scenery)
                : (0, RoomSceneries.Default);
        }
    }

    public void UpdateRoundStake(Guid lobbyId, long roundStake)
    {
        lock (_sync)
        {
            if (_lobbies.TryGetValue(lobbyId, out var lobby) && roundStake > 0)
            {
                lobby.RoundStake = roundStake;
            }
        }
    }

    public bool IsChipTable(Guid lobbyId)
    {
        lock (_sync)
        {
            return _lobbies.TryGetValue(lobbyId, out var lobby) && lobby.IsChipTable;
        }
    }

    public bool Close(Guid lobbyId)
    {
        lock (_sync)
        {
            return _lobbies.Remove(lobbyId);
        }
    }

    public bool Heartbeat(Guid lobbyId, Guid userId)
    {
        lock (_sync)
        {
            var now = timeProvider.GetUtcNow();
            RemoveExpiredMembers(now);
            if (!_lobbies.TryGetValue(lobbyId, out var lobby)
                || !lobby.Members.TryGetValue(userId, out var member))
            {
                return false;
            }

            member.LastSeenAt = now;
            return true;
        }
    }

    private void RemoveExpiredMembers(DateTimeOffset now)
    {
        var leaseCutoff = now - MemberLease;
        foreach (var lobby in _lobbies.Values.ToArray())
        {
            foreach (var userId in lobby.Members.Values
                .Where(member => member.LastSeenAt <= leaseCutoff)
                .Select(member => member.UserId)
                .ToArray())
            {
                lobby.Members.Remove(userId);
            }

            if (lobby.Members.Count == 0)
            {
                lobby.EmptySinceAt ??= now;

                // Chip tables stay open while empty: staff close them.
                if (!lobby.IsChipTable && lobby.EmptySinceAt.Value.Add(EmptyLobbyLifetime) <= now)
                {
                    _lobbies.Remove(lobby.LobbyId);
                }
            }
            else if (!lobby.Members.ContainsKey(lobby.HostUserId))
            {
                var nextHost = lobby.Members.Values
                    .OrderBy(member => member.JoinedAt)
                    .First();
                lobby.HostUserId = nextHost.UserId;
                lobby.HostName = nextHost.Name;
            }
        }
    }

    private Membership? FindMembership(Guid userId)
    {
        foreach (var lobby in _lobbies.Values)
        {
            if (lobby.Members.ContainsKey(userId))
            {
                return new Membership(lobby);
            }
        }

        return null;
    }

    public void UpdateTableState(Guid lobbyId, int seatedCount, int seatedHumanCount, bool allowBots)
    {
        lock (_sync)
        {
            if (!_lobbies.TryGetValue(lobbyId, out var lobby))
            {
                return;
            }

            lobby.SeatedCount = Math.Max(0, seatedCount);
            lobby.SeatedHumanCount = Math.Max(0, seatedHumanCount);
            if (!allowBots)
            {
                lobby.AllowBots = false;
            }
        }
    }

    private static int CountWatching(Lobby lobby) =>
        Math.Max(0, lobby.Members.Count - lobby.SeatedHumanCount);

    private static bool IsRoleFull(Lobby lobby, CoopLobbyRole role)
    {
        var roleCount = lobby.Members.Values.Count(member => member.Role == role);
        return role == CoopLobbyRole.Player
            ? roleCount >= lobby.PlayerCapacity
            : roleCount >= SpectatorCapacity;
    }

    private static CoopLobbySummaryResponse ToSummary(Lobby lobby)
    {
        return new CoopLobbySummaryResponse(
            lobby.LobbyId,
            lobby.Name,
            lobby.HostName,
            lobby.Members.Values.Count(member => member.Role == CoopLobbyRole.Player),
            lobby.PlayerCapacity,
            lobby.Members.Values.Count(member => member.Role == CoopLobbyRole.Spectator),
            SpectatorCapacity,
            lobby.CreatedAt,
            lobby.IsPrivate,
            lobby.GameMode,
            lobby.AllowBots,
            lobby.SeatedCount,
            CountWatching(lobby),
            lobby.IsChipTable,
            lobby.RoundStake,
            lobby.Scenery);
    }

    private static CoopLobbyResponse ToResponse(Lobby lobby, Guid viewerUserId)
    {
        var members = lobby.Members.Values
            .OrderByDescending(member => member.UserId == lobby.HostUserId)
            .ThenBy(member => member.Role)
            .ThenBy(member => member.JoinedAt)
            .Select(member => new CoopLobbyMemberResponse(
                member.Name,
                FormatRole(member.Role),
                member.UserId == lobby.HostUserId))
            .ToArray();

        return new CoopLobbyResponse(
            lobby.LobbyId,
            lobby.Name,
            lobby.HostName,
            lobby.Members.Values.Count(member => member.Role == CoopLobbyRole.Player),
            lobby.PlayerCapacity,
            lobby.Members.Values.Count(member => member.Role == CoopLobbyRole.Spectator),
            SpectatorCapacity,
            lobby.CreatedAt,
            lobby.Members.TryGetValue(viewerUserId, out var viewer)
                ? FormatRole(viewer.Role)
                : null,
            members,
            lobby.IsPrivate,
            lobby.GameMode,
            lobby.AllowBots,
            lobby.SeatedCount,
            CountWatching(lobby),
            lobby.IsChipTable,
            lobby.RoundStake,
            lobby.Scenery);
    }

    private static string FormatRole(CoopLobbyRole role) =>
        role == CoopLobbyRole.Player ? "player" : "spectator";

    private static string? NormalizeLobbyName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var normalized = name.Trim();
        return normalized.Length is < 3 or > 32 || normalized.Any(char.IsControl)
            ? null
            : normalized;
    }

    private static CardGameModeSpec? NormalizeGameMode(string? gameMode) =>
        CardGameModeCatalog.TryNormalize(gameMode, out var spec)
            ? spec
            : null;

    private static bool TryCreatePasswordHash(
        bool isPrivate,
        string? password,
        out byte[]? salt,
        out byte[]? hash)
    {
        salt = null;
        hash = null;
        if (!isPrivate)
        {
            return string.IsNullOrWhiteSpace(password);
        }

        if (string.IsNullOrWhiteSpace(password)
            || password.Length is < 4 or > 64
            || password.Any(char.IsControl))
        {
            return false;
        }

        salt = RandomNumberGenerator.GetBytes(PasswordSaltSize);
        hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            PasswordIterationCount,
            HashAlgorithmName.SHA256,
            PasswordHashSize);
        return true;
    }

    private static bool VerifyPassword(Lobby lobby, string? password)
    {
        if (!lobby.IsPrivate)
        {
            return true;
        }

        if (string.IsNullOrEmpty(password)
            || password.Length > 64
            || lobby.PasswordSalt is null
            || lobby.PasswordHash is null)
        {
            return false;
        }

        var candidateHash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            lobby.PasswordSalt,
            PasswordIterationCount,
            HashAlgorithmName.SHA256,
            PasswordHashSize);
        return CryptographicOperations.FixedTimeEquals(candidateHash, lobby.PasswordHash);
    }

    private static string NormalizePlayerName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Jogador";
        }

        var normalized = string.Concat(name.Where(character => !char.IsControl(character))).Trim();
        if (normalized.Length == 0)
        {
            return "Jogador";
        }

        return normalized.Length <= 32 ? normalized : normalized[..32];
    }

    private sealed class Lobby(
        Guid lobbyId,
        string name,
        string gameMode,
        int playerCapacity,
        bool isPrivate,
        bool allowBots,
        byte[]? passwordSalt,
        byte[]? passwordHash,
        DateTimeOffset createdAt)
    {
        public Guid LobbyId { get; } = lobbyId;
        public string Name { get; } = name;
        public string GameMode { get; } = gameMode;
        public int PlayerCapacity { get; } = playerCapacity;
        public bool IsPrivate { get; } = isPrivate;
        public bool AllowBots { get; set; } = allowBots;
        public bool IsChipTable { get; init; }
        public long RoundStake { get; set; }
        public string Scenery { get; init; } = RoomSceneries.Default;
        public int SeatedCount { get; set; }
        public int SeatedHumanCount { get; set; }
        public byte[]? PasswordSalt { get; } = passwordSalt;
        public byte[]? PasswordHash { get; } = passwordHash;
        public DateTimeOffset CreatedAt { get; } = createdAt;
        public Guid HostUserId { get; set; }
        public string HostName { get; set; } = "Jogador";
        public DateTimeOffset? EmptySinceAt { get; set; }
        public Dictionary<Guid, Member> Members { get; } = [];
    }

    private sealed class Member(
        Guid userId,
        string name,
        CoopLobbyRole role,
        DateTimeOffset joinedAt,
        DateTimeOffset lastSeenAt)
    {
        public Guid UserId { get; } = userId;
        public string Name { get; } = name;
        public CoopLobbyRole Role { get; set; } = role;
        public DateTimeOffset JoinedAt { get; } = joinedAt;
        public DateTimeOffset LastSeenAt { get; set; } = lastSeenAt;
    }

    private sealed record Membership(Lobby Lobby);
}
