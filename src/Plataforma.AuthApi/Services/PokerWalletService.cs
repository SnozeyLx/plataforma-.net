using Microsoft.EntityFrameworkCore;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services;

/// <summary>Reads and awards the persistent Poker Party casual-coin wallet.</summary>
public sealed class PokerWalletService(
    PlatformDbContext dbContext,
    TimeProvider timeProvider)
{
    public const string GameSlug = "poker-party";
    public const long StarterCoins = 1200;
    public const long TimedBonusCoins = 600;
    public static readonly TimeSpan BonusCooldown = TimeSpan.FromHours(3);

    public async Task<PokerWalletStatus?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var wallet = await GetOrCreateAsync(userId, cancellationToken);
        return wallet is null ? null : ToStatus(wallet, timeProvider.GetUtcNow().UtcDateTime, claimed: false);
    }

    public async Task<long?> GetCoinsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var wallet = await GetOrCreateAsync(userId, cancellationToken);
        return wallet?.Coins;
    }

    /// <summary>
    /// Applies a signed coin change. With <paramref name="settlementId"/>, a retry of the same report (the game server
    /// timed out waiting) returns the current balance without applying the change again.
    /// </summary>
    public async Task<long?> ApplyDeltaAsync(Guid userId, long delta, Guid? settlementId, CancellationToken cancellationToken)
    {
        var wallet = await GetOrCreateAsync(userId, cancellationToken);
        if (wallet is null)
        {
            return null;
        }

        if (delta == 0)
        {
            return wallet.Coins;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        if (settlementId is { } receiptId)
        {
            var receipt = new GameWalletDeltaReceipt { Id = receiptId, UserId = userId, GameId = wallet.GameId, Delta = delta, AppliedAtUtc = now };
            dbContext.GameWalletDeltaReceipts.Add(receipt);
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Already applied by an earlier attempt of the same report.
                await transaction.RollbackAsync(CancellationToken.None);
                dbContext.Entry(receipt).State = EntityState.Detached;
                return await ReadCoinsAsync(userId, wallet.GameId, cancellationToken);
            }
        }

        if (delta > 0)
        {
            await dbContext.GameWallets
                .Where(entry => entry.UserId == userId && entry.GameId == wallet.GameId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            entry => entry.Coins,
                            entry => entry.Coins > long.MaxValue - delta ? long.MaxValue : entry.Coins + delta)
                        .SetProperty(entry => entry.UpdatedAtUtc, now),
                    cancellationToken);
        }
        else
        {
            var loss = delta == long.MinValue ? long.MaxValue : -delta;
            await dbContext.GameWallets
                .Where(entry => entry.UserId == userId && entry.GameId == wallet.GameId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(
                            entry => entry.Coins,
                            entry => entry.Coins <= loss ? 0L : entry.Coins - loss)
                        .SetProperty(entry => entry.UpdatedAtUtc, now),
                    cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await ReadCoinsAsync(userId, wallet.GameId, cancellationToken);
    }

    private Task<long?> ReadCoinsAsync(Guid userId, Guid gameId, CancellationToken cancellationToken) =>
        dbContext.GameWallets
            .AsNoTracking()
            .Where(entry => entry.UserId == userId && entry.GameId == gameId)
            .Select(entry => (long?)entry.Coins)
            .SingleAsync(cancellationToken);

    public async Task<PokerWalletStatus?> ClaimBonusAsync(Guid userId, CancellationToken cancellationToken)
    {
        var wallet = await GetOrCreateAsync(userId, cancellationToken);
        if (wallet is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var earliestClaimAt = now - BonusCooldown;
        var updatedCount = await dbContext.GameWallets
            .Where(entry =>
                entry.UserId == userId
                && entry.GameId == wallet.GameId
                && entry.Coins <= long.MaxValue - TimedBonusCoins
                && (entry.LastBonusClaimedAtUtc == null || entry.LastBonusClaimedAtUtc <= earliestClaimAt))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Coins, entry => entry.Coins + TimedBonusCoins)
                    .SetProperty(entry => entry.LastBonusClaimedAtUtc, now)
                    .SetProperty(entry => entry.UpdatedAtUtc, now),
                cancellationToken);

        var updatedWallet = await dbContext.GameWallets
            .AsNoTracking()
            .SingleAsync(
                entry => entry.UserId == userId && entry.GameId == wallet.GameId,
                cancellationToken);
        return ToStatus(updatedWallet, now, claimed: updatedCount == 1);
    }

    private async Task<GameWallet?> GetOrCreateAsync(Guid userId, CancellationToken cancellationToken)
    {
        var gameId = await dbContext.Games
            .Where(game => game.Slug == GameSlug)
            .Select(game => (Guid?)game.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (gameId is null || !await dbContext.GameEntitlements
                .AnyAsync(entry => entry.UserId == userId && entry.GameId == gameId, cancellationToken))
        {
            return null;
        }

        var wallet = await dbContext.GameWallets
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entry => entry.UserId == userId && entry.GameId == gameId,
                cancellationToken);
        if (wallet is not null)
        {
            return wallet;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        wallet = new GameWallet
        {
            UserId = userId,
            GameId = gameId.Value,
            Coins = StarterCoins,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        dbContext.GameWallets.Add(wallet);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return wallet;
        }
        catch (DbUpdateException)
        {
            dbContext.Entry(wallet).State = EntityState.Detached;
            var concurrentlyCreatedWallet = await dbContext.GameWallets
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    entry => entry.UserId == userId && entry.GameId == gameId,
                    cancellationToken);
            if (concurrentlyCreatedWallet is null)
            {
                throw;
            }

            return concurrentlyCreatedWallet;
        }
    }

    private static PokerWalletStatus ToStatus(GameWallet wallet, DateTime nowUtc, bool claimed)
    {
        var nextClaimAtUtc = wallet.LastBonusClaimedAtUtc?.Add(BonusCooldown);
        return new PokerWalletStatus(
            wallet.Coins,
            TimedBonusCoins,
            nextClaimAtUtc,
            wallet.Coins <= long.MaxValue - TimedBonusCoins
            && (nextClaimAtUtc is null || nextClaimAtUtc <= nowUtc),
            claimed);
    }
}

/// <summary>Represents the spendable balance and availability of the timed Poker Party bonus.</summary>
public sealed record PokerWalletStatus(
    long Coins,
    long BonusCoins,
    DateTime? NextBonusAtUtc,
    bool CanClaimBonus,
    bool Claimed);
