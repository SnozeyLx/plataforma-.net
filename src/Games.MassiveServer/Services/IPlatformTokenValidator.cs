namespace Games.MassiveServer.Services;

/// <summary>Validates platform access tokens locally or through the central authentication API.</summary>
public interface IPlatformTokenValidator
{
    /// <summary>Validates an access token and returns the authenticated player identity.</summary>
    Task<ValidatedPlayer?> ValidateAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>Verifies whether the authenticated player owns the specified published game.</summary>
    Task<bool> HasEntitlementAsync(
        string accessToken,
        string gameSlug,
        CancellationToken cancellationToken);

    /// <summary>Fetches the player's persistent Poker Party coin balance from the Auth API.</summary>
    Task<long?> GetPokerWalletBalanceAsync(
        Guid userId,
        string? accessToken,
        CancellationToken cancellationToken) =>
        Task.FromResult<long?>(null);

    /// <summary>Applies a signed delta to the player's persistent Poker Party coin balance.</summary>
    /// <remarks>Returns <c>null</c> when the platform refuses it; throws on network errors or 5xx (worth retrying).</remarks>
    Task<long?> ApplyPokerWalletDeltaAsync(
        Guid userId,
        long delta,
        Guid settlementId,
        CancellationToken cancellationToken) =>
        Task.FromResult<long?>(null);

    /// <summary>Whether the player may create chip tables (platform administrator or studio member).</summary>
    Task<bool> CanHostChipTablesAsync(string accessToken, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    /// <summary>Locks the chosen chips of a player at a chip table and opens a session.</summary>
    Task<ChipBuyInResult> ChipBuyInAsync(
        string tableKey,
        Guid userId,
        IReadOnlyList<ChipCount> chips,
        CancellationToken cancellationToken) =>
        Task.FromResult(new ChipBuyInResult(false, Guid.Empty, 0, "Mesas de fichas indisponíveis."));

    /// <summary>Settles a finished hand of a chip table. True when applied (or already applied).</summary>
    Task<bool> ChipSettleHandAsync(
        string tableKey,
        string handKey,
        IReadOnlyList<(Guid SessionId, long StackUnits)> stacks,
        CancellationToken cancellationToken) =>
        Task.FromResult(false);

    /// <summary>Keeps the table's chip sessions alive.</summary>
    Task ChipHeartbeatAsync(string tableKey, IReadOnlyList<Guid> sessionIds, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    /// <summary>Pays a chip session back as chips. True when closed (or already closed).</summary>
    Task<bool> ChipCashOutAsync(Guid sessionId, string reason, CancellationToken cancellationToken) =>
        Task.FromResult(false);
}

/// <summary>Chips of one denomination.</summary>
public sealed record ChipCount(int FaceValue, int Count);

/// <summary>Result of locking chips for a seat.</summary>
public sealed record ChipBuyInResult(bool Success, Guid SessionId, long Units, string? Error);

/// <summary>Represents the validated identity extracted from a platform access token.</summary>
public sealed record ValidatedPlayer(Guid UserId, string? PlayerName = null);
