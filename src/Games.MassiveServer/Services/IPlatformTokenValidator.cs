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
    Task<long?> ApplyPokerWalletDeltaAsync(
        Guid userId,
        long delta,
        CancellationToken cancellationToken) =>
        Task.FromResult<long?>(null);
}

/// <summary>Represents the validated identity extracted from a platform access token.</summary>
public sealed record ValidatedPlayer(Guid UserId, string? PlayerName = null);
