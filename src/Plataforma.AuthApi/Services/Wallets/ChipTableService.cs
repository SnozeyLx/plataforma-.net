using Microsoft.EntityFrameworkCore;
using Plataforma.AuthApi.Contracts;
using Plataforma.Database;
using Plataforma.Database.Entities;
using Plataforma.Database.Identity;

namespace Plataforma.AuthApi.Services.Wallets;

/// <summary>
/// Chip tables: players bring chip items from the inventory to a table, the game server reports the stacks after
/// every hand, and on leaving the player gets the final stack back as chips. Face value is always conserved:
/// chips lost go to the bank, chips won come from the bank (the bank mints a denomination only when it has none).
/// </summary>
public interface IChipTableService
{
    /// <summary>Gets the player's chips for a game, grouped by denomination.</summary>
    Task<ChipWalletResponse?> GetChipsAsync(Guid userId, string gameSlug, CancellationToken cancellationToken);

    /// <summary>Seats a player at a table, locking the chosen chips as in play.</summary>
    Task<ServiceResult<ChipSessionResponse>> BuyInAsync(string tableKey, ChipBuyInRequest request, CancellationToken cancellationToken);

    /// <summary>Applies the stacks after a hand; the total of the reported stacks can never change. Idempotent per hand.</summary>
    Task<ServiceResult<ChipHandSettlementResponse>> SettleHandAsync(string tableKey, ChipHandSettlementRequest request, CancellationToken cancellationToken);

    /// <summary>Marks open sessions of a table as still alive.</summary>
    Task<int> HeartbeatAsync(string tableKey, IReadOnlyList<Guid> sessionIds, CancellationToken cancellationToken);

    /// <summary>Closes a session and pays the final stack back as chips.</summary>
    Task<ServiceResult<ChipCashOutResponse>> CashOutAsync(Guid sessionId, string reason, CancellationToken cancellationToken);

    /// <summary>Closes sessions the game server stopped reporting (crash), paying the last settled stack.</summary>
    Task<int> SweepStaleSessionsAsync(TimeSpan maxIdle, CancellationToken cancellationToken);
}

/// <inheritdoc />
public sealed class ChipTableService(
    PlatformDbContext database,
    TimeProvider timeProvider,
    ILogger<ChipTableService> logger) : IChipTableService
{
    /// <summary>The system account that holds chips lost at tables and pays chips won.</summary>
    public static readonly Guid BankUserId = Guid.Parse("00000000-0000-4000-8000-00000000c41b");

    /// <summary>Largest buy-in accepted, in chip units (protects against absurd requests).</summary>
    public const long MaxBuyInUnits = 1_000_000;

    /// <inheritdoc />
    public async Task<ChipWalletResponse?> GetChipsAsync(Guid userId, string gameSlug, CancellationToken cancellationToken)
    {
        var gameId = await database.Games.AsNoTracking().Where(game => game.Slug == gameSlug).Select(game => (Guid?)game.Id).SingleOrDefaultAsync(cancellationToken);
        if (gameId is null)
        {
            return null;
        }

        var chips = await LoadChipItemsAsync(gameId.Value, cancellationToken);
        var chipIds = chips.Select(chip => chip.Id).ToArray();
        var counts = await database.UserInventoryItems.AsNoTracking()
            .Where(copy => copy.UserId == userId && chipIds.Contains(copy.ItemId))
            .GroupBy(copy => new { copy.ItemId, copy.Status })
            .Select(group => new { group.Key.ItemId, group.Key.Status, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var denominations = chips.Select(chip => new ChipDenominationResponse(
            chip.Slug,
            chip.Name,
            chip.FaceValue!.Value,
            counts.Where(row => row.ItemId == chip.Id && row.Status == InventoryItemStatus.Owned).Sum(row => row.Count),
            counts.Where(row => row.ItemId == chip.Id && row.Status == InventoryItemStatus.InPlay).Sum(row => row.Count),
            chip.ImageUrl)).ToArray();

        var open = await database.ChipTableSessions.AsNoTracking()
            .Where(session => session.UserId == userId && session.GameId == gameId && session.Status == ChipTableSessionStatus.Open)
            .OrderByDescending(session => session.OpenedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        return new ChipWalletResponse(
            gameSlug,
            denominations.Sum(chip => (long)chip.FaceValue * chip.FreeCount),
            denominations.Sum(chip => (long)chip.FaceValue * chip.InPlayCount),
            denominations,
            open is null ? null : ToResponse(open));
    }

    /// <inheritdoc />
    public async Task<ServiceResult<ChipSessionResponse>> BuyInAsync(string tableKey, ChipBuyInRequest request, CancellationToken cancellationToken)
    {
        if (!IsValidKey(tableKey))
        {
            return ServiceResult<ChipSessionResponse>.Fail(ServiceResultStatus.ValidationFailed, "Mesa inválida.");
        }

        var gameId = await database.Games.AsNoTracking().Where(game => game.Slug == request.GameSlug).Select(game => (Guid?)game.Id).SingleOrDefaultAsync(cancellationToken);
        if (gameId is null)
        {
            return ServiceResult<ChipSessionResponse>.Fail(ServiceResultStatus.NotFound, "Jogo não encontrado.");
        }

        var chips = (await LoadChipItemsAsync(gameId.Value, cancellationToken)).ToDictionary(chip => chip.FaceValue!.Value);
        var wanted = (request.Chips ?? []).Where(chip => chip.Count > 0).GroupBy(chip => chip.FaceValue)
            .ToDictionary(group => group.Key, group => group.Sum(chip => chip.Count));
        if (wanted.Count == 0 || wanted.Keys.Any(face => !chips.ContainsKey(face)))
        {
            return ServiceResult<ChipSessionResponse>.Fail(ServiceResultStatus.ValidationFailed, "Escolha as fichas que vai levar para a mesa.");
        }

        var buyIn = wanted.Sum(entry => (long)entry.Key * entry.Value);
        if (buyIn > MaxBuyInUnits)
        {
            return ServiceResult<ChipSessionResponse>.Fail(ServiceResultStatus.ValidationFailed, "Entrada acima do limite.");
        }

        // A retried buy-in (the game server timed out waiting for us) gets the session it already created.
        var previous = await FindByRequestAsync(request, cancellationToken);
        if (previous is not null)
        {
            return previous;
        }

        var alreadySeated = await database.ChipTableSessions.AnyAsync(
            session => session.UserId == request.UserId && session.Status == ChipTableSessionStatus.Open,
            cancellationToken);
        if (alreadySeated)
        {
            return AlreadySeated();
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var session = new ChipTableSession
        {
            UserId = request.UserId,
            GameId = gameId.Value,
            TableKey = tableKey,
            BuyInUnits = buyIn,
            StackUnits = buyIn,
            Status = ChipTableSessionStatus.Open,
            OpenUserId = request.UserId,
            RequestId = request.RequestId,
            OpenedAtUtc = nowUtc,
            LastSeenAtUtc = nowUtc
        };

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        database.ChipTableSessions.Add(session);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A concurrent buy-in won: the same request (retry) or another table for this player.
            await transaction.RollbackAsync(CancellationToken.None);
            database.ChangeTracker.Clear();
            return await FindByRequestAsync(request, cancellationToken) ?? AlreadySeated();
        }

        foreach (var (face, count) in wanted)
        {
            var itemId = chips[face].Id;
            var ids = await database.UserInventoryItems
                .Where(copy => copy.UserId == request.UserId && copy.ItemId == itemId && copy.Status == InventoryItemStatus.Owned)
                .OrderBy(copy => copy.AcquiredAtUtc)
                .Select(copy => copy.Id)
                .Take(count)
                .ToListAsync(cancellationToken);
            var locked = ids.Count < count
                ? 0
                : await database.UserInventoryItems
                    .Where(copy => ids.Contains(copy.Id) && copy.UserId == request.UserId && copy.Status == InventoryItemStatus.Owned)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(copy => copy.Status, InventoryItemStatus.InPlay)
                            .SetProperty(copy => copy.ChipSessionId, session.Id),
                        cancellationToken);
            if (locked != count)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                database.ChangeTracker.Clear();
                return ServiceResult<ChipSessionResponse>.Fail(
                    ServiceResultStatus.Conflict,
                    $"Você não tem {count} {chips[face].Name} livres (fichas anunciadas no mercado não podem ir para a mesa).");
            }
        }

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Chip session {SessionId}: {UserId} sat at {TableKey} with {Units} units.", session.Id, request.UserId, tableKey, buyIn);
        return ServiceResult<ChipSessionResponse>.Created(ToResponse(session));
    }

    /// <inheritdoc />
    public async Task<ServiceResult<ChipHandSettlementResponse>> SettleHandAsync(
        string tableKey,
        ChipHandSettlementRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsValidKey(tableKey) || !IsValidKey(request.HandKey))
        {
            return ServiceResult<ChipHandSettlementResponse>.Fail(ServiceResultStatus.ValidationFailed, "Mão inválida.");
        }

        if (await database.ChipHandSettlements.AnyAsync(entry => entry.TableKey == tableKey && entry.HandKey == request.HandKey, cancellationToken))
        {
            return ServiceResult<ChipHandSettlementResponse>.Ok(new ChipHandSettlementResponse(tableKey, request.HandKey, 0, true));
        }

        var reports = request.Stacks ?? [];
        if (reports.Count == 0 || reports.Select(report => report.SessionId).Distinct().Count() != reports.Count || reports.Any(report => report.StackUnits < 0))
        {
            return ServiceResult<ChipHandSettlementResponse>.Fail(ServiceResultStatus.ValidationFailed, "Relatório da mão inválido.");
        }

        var sessionIds = reports.Select(report => report.SessionId).ToArray();
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

        // 1. Claim the hand: a concurrent retry of the same hand waits here and then sees it as settled.
        var settlement = new ChipHandSettlement { TableKey = tableKey, HandKey = request.HandKey, SettledAtUtc = nowUtc };
        database.ChipHandSettlements.Add(settlement);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            database.ChangeTracker.Clear();
            return ServiceResult<ChipHandSettlementResponse>.Ok(new ChipHandSettlementResponse(tableKey, request.HandKey, 0, true));
        }

        var sessions = await database.ChipTableSessions.AsNoTracking()
            .Where(session => sessionIds.Contains(session.Id))
            .ToListAsync(cancellationToken);
        if (sessions.Count != reports.Count
            || sessions.Any(session => session.TableKey != tableKey || session.Status != ChipTableSessionStatus.Open))
        {
            await transaction.RollbackAsync(CancellationToken.None);
            database.ChangeTracker.Clear();
            return ServiceResult<ChipHandSettlementResponse>.Fail(ServiceResultStatus.Conflict, "Algum jogador da mão não está sentado nesta mesa.");
        }

        // Chips only change hands: the table total before and after the hand must be identical.
        var before = sessions.Sum(session => session.StackUnits);
        var after = reports.Sum(report => report.StackUnits);
        if (before != after)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            database.ChangeTracker.Clear();
            logger.LogError("Chip hand {TableKey}/{HandKey} rejected: stacks went from {Before} to {After}.", tableKey, request.HandKey, before, after);
            return ServiceResult<ChipHandSettlementResponse>.Fail(ServiceResultStatus.ValidationFailed, "A soma das fichas da mesa mudou; mão rejeitada.");
        }

        // 2. Each stack changes only if the session is still open with the stack this hand started from. A cash-out
        //    (or the sweeper) closing a seat meanwhile makes the whole hand fail, so no chip is created or lost.
        long moved = 0;
        foreach (var session in sessions)
        {
            var stack = reports.First(report => report.SessionId == session.Id).StackUnits;
            moved += Math.Max(0, stack - session.StackUnits);
            var expected = session.StackUnits;
            var updated = await database.ChipTableSessions
                .Where(entry => entry.Id == session.Id && entry.Status == ChipTableSessionStatus.Open && entry.StackUnits == expected)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(entry => entry.StackUnits, stack)
                        .SetProperty(entry => entry.LastSeenAtUtc, nowUtc),
                    cancellationToken);
            if (updated != 1)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                database.ChangeTracker.Clear();
                logger.LogWarning("Chip hand {TableKey}/{HandKey} rejected: session {SessionId} changed while settling.", tableKey, request.HandKey, session.Id);
                return ServiceResult<ChipHandSettlementResponse>.Fail(ServiceResultStatus.Conflict, "Um jogador saiu da mesa enquanto a mão era registrada; mão rejeitada.");
            }
        }

        await database.ChipHandSettlements
            .Where(entry => entry.Id == settlement.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.MovedUnits, moved), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ServiceResult<ChipHandSettlementResponse>.Ok(new ChipHandSettlementResponse(tableKey, request.HandKey, moved, false));
    }

    /// <inheritdoc />
    public async Task<int> HeartbeatAsync(string tableKey, IReadOnlyList<Guid> sessionIds, CancellationToken cancellationToken)
    {
        if (sessionIds.Count == 0)
        {
            return 0;
        }

        var ids = sessionIds.Distinct().ToArray();
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        return await database.ChipTableSessions
            .Where(session => ids.Contains(session.Id) && session.TableKey == tableKey && session.Status == ChipTableSessionStatus.Open)
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.LastSeenAtUtc, nowUtc), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ServiceResult<ChipCashOutResponse>> CashOutAsync(Guid sessionId, string reason, CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        await EnsureBankUserAsync(nowUtc, cancellationToken);

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

        // 1. Claim the session: only one cash-out can close it.
        var closed = await database.ChipTableSessions
            .Where(session => session.Id == sessionId && session.Status == ChipTableSessionStatus.Open)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(session => session.Status, ChipTableSessionStatus.Closed)
                    .SetProperty(session => session.OpenUserId, (Guid?)null)
                    .SetProperty(session => session.CloseReason, Truncate(reason, 32))
                    .SetProperty(session => session.ClosedAtUtc, nowUtc),
                cancellationToken);
        if (closed == 0)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return ServiceResult<ChipCashOutResponse>.Fail(ServiceResultStatus.Conflict, "Esta sessão de mesa já foi encerrada.");
        }

        var session = await database.ChipTableSessions.AsNoTracking().SingleAsync(entry => entry.Id == sessionId, cancellationToken);
        var chips = await LoadChipItemsAsync(session.GameId, cancellationToken);
        var faceByItem = chips.ToDictionary(chip => chip.Id, chip => chip.FaceValue!.Value);

        // 2. The chips the player brought. Keep as many of their own as fit the final stack (largest first).
        var own = await database.UserInventoryItems
            .Where(copy => copy.ChipSessionId == sessionId && copy.Status == InventoryItemStatus.InPlay && copy.UserId == session.UserId)
            .ToListAsync(cancellationToken);
        var remaining = session.StackUnits;
        var kept = new List<UserInventoryItem>();
        foreach (var copy in own.OrderByDescending(copy => faceByItem.GetValueOrDefault(copy.ItemId)).ThenBy(copy => copy.AcquiredAtUtc))
        {
            var face = faceByItem.GetValueOrDefault(copy.ItemId);
            if (face > 0 && face <= remaining)
            {
                kept.Add(copy);
                remaining -= face;
            }
        }

        foreach (var copy in own)
        {
            copy.ChipSessionId = null;
            copy.Status = InventoryItemStatus.Owned;
            if (!kept.Contains(copy))
            {
                // Lost at the table (or exchanged for change): the bank holds it now.
                copy.UserId = BankUserId;
                copy.AcquisitionType = "TableLoss";
                copy.AcquiredPriceCents = 0;
                copy.AcquiredAtUtc = nowUtc;
            }
        }

        await database.SaveChangesAsync(cancellationToken);

        // 3. Pay the rest from the bank, largest denomination first; mint only what the bank does not have.
        //    Bank chips move with a conditional UPDATE (still the bank's?), so two cash-outs running at the same
        //    time can never both take the same chip: the loser simply picks other chips (or mints).
        var paidCount = new Dictionary<int, int>();
        foreach (var chip in chips.OrderByDescending(chip => chip.FaceValue))
        {
            var face = chip.FaceValue!.Value;
            var needed = (int)Math.Min(int.MaxValue, remaining / face);
            if (needed == 0)
            {
                continue;
            }

            var fromBank = 0;
            for (var attempt = 0; attempt < 3 && fromBank < needed; attempt++)
            {
                var candidates = await database.UserInventoryItems.AsNoTracking()
                    .Where(copy => copy.UserId == BankUserId && copy.ItemId == chip.Id && copy.Status == InventoryItemStatus.Owned)
                    .OrderBy(copy => copy.AcquiredAtUtc)
                    .Select(copy => copy.Id)
                    .Take(needed - fromBank)
                    .ToListAsync(cancellationToken);
                if (candidates.Count == 0)
                {
                    break;
                }

                fromBank += await database.UserInventoryItems
                    .Where(copy => candidates.Contains(copy.Id) && copy.UserId == BankUserId && copy.Status == InventoryItemStatus.Owned)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(copy => copy.UserId, session.UserId)
                            .SetProperty(copy => copy.AcquisitionType, "TableWin")
                            .SetProperty(copy => copy.AcquiredPriceCents, 0)
                            .SetProperty(copy => copy.AcquiredAtUtc, nowUtc),
                        cancellationToken);
            }

            for (var index = fromBank; index < needed; index++)
            {
                database.UserInventoryItems.Add(new UserInventoryItem
                {
                    UserId = session.UserId,
                    ItemId = chip.Id,
                    Status = InventoryItemStatus.Owned,
                    AcquisitionType = "TableWin",
                    AcquiredPriceCents = 0,
                    AcquiredAtUtc = nowUtc
                });
            }

            paidCount[face] = needed;
            remaining -= (long)needed * face;
        }

        if (remaining != 0)
        {
            // Only possible without a 1-unit chip in the catalog: refuse rather than lose value.
            await transaction.RollbackAsync(CancellationToken.None);
            database.ChangeTracker.Clear();
            logger.LogError("Chip session {SessionId} could not pay {Remaining} units: no matching denomination.", sessionId, remaining);
            return ServiceResult<ChipCashOutResponse>.Fail(ServiceResultStatus.Unavailable, "Não foi possível devolver as fichas agora. Tente novamente.");
        }

        var net = session.StackUnits - session.BuyInUnits;
        database.UserNotifications.Add(new UserNotification
        {
            UserId = session.UserId,
            Type = NotificationType.Market,
            Title = net > 0 ? "Você ganhou fichas!" : "Você saiu da mesa de fichas",
            Body = net switch
            {
                > 0 => $"Saiu com {session.StackUnits} em fichas (+{net}). Elas já estão no seu inventário.",
                < 0 => $"Saiu com {session.StackUnits} em fichas ({net}). Elas já estão no seu inventário.",
                _ => $"Saiu com {session.StackUnits} em fichas, o mesmo que levou."
            },
            ActionPath = "/inventario",
            CreatedAtUtc = nowUtc
        });

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var returnedCount = kept
            .GroupBy(copy => faceByItem[copy.ItemId])
            .ToDictionary(group => group.Key, group => group.Count());
        foreach (var (face, count) in paidCount)
        {
            returnedCount[face] = returnedCount.GetValueOrDefault(face) + count;
        }

        var returned = returnedCount
            .Where(entry => entry.Value > 0)
            .OrderByDescending(entry => entry.Key)
            .Select(entry => new ChipCountRequest(entry.Key, entry.Value))
            .ToArray();
        logger.LogInformation(
            "Chip session {SessionId} closed ({Reason}): {UserId} left with {Final} of {BuyIn} units.",
            sessionId,
            reason,
            session.UserId,
            session.StackUnits,
            session.BuyInUnits);
        return ServiceResult<ChipCashOutResponse>.Ok(
            new ChipCashOutResponse(sessionId, session.UserId, session.BuyInUnits, session.StackUnits, net, returned));
    }

    /// <inheritdoc />
    public async Task<int> SweepStaleSessionsAsync(TimeSpan maxIdle, CancellationToken cancellationToken)
    {
        var cutoffUtc = timeProvider.GetUtcNow().UtcDateTime - maxIdle;
        var stale = await database.ChipTableSessions.AsNoTracking()
            .Where(session => session.Status == ChipTableSessionStatus.Open && session.LastSeenAtUtc < cutoffUtc)
            .Select(session => session.Id)
            .Take(100)
            .ToListAsync(cancellationToken);

        var count = 0;
        foreach (var sessionId in stale)
        {
            database.ChangeTracker.Clear();
            var result = await CashOutAsync(sessionId, "Swept", cancellationToken);
            if (result.Status == ServiceResultStatus.Ok)
            {
                count++;
            }
        }

        return count;
    }

    private async Task<ServiceResult<ChipSessionResponse>?> FindByRequestAsync(ChipBuyInRequest request, CancellationToken cancellationToken)
    {
        if (request.RequestId is not { } requestId)
        {
            return null;
        }

        var existing = await database.ChipTableSessions.AsNoTracking()
            .SingleOrDefaultAsync(session => session.RequestId == requestId, cancellationToken);
        if (existing is null)
        {
            return null;
        }

        return existing.UserId == request.UserId
            ? ServiceResult<ChipSessionResponse>.Ok(ToResponse(existing))
            : ServiceResult<ChipSessionResponse>.Fail(ServiceResultStatus.Conflict, "Pedido de entrada repetido com outro jogador.");
    }

    private static ServiceResult<ChipSessionResponse> AlreadySeated() =>
        ServiceResult<ChipSessionResponse>.Fail(ServiceResultStatus.Conflict, "Você já está em uma mesa de fichas. Saia dela antes de entrar em outra.");

    private async Task<List<GameItem>> LoadChipItemsAsync(Guid gameId, CancellationToken cancellationToken) =>
        await database.GameItems.AsNoTracking()
            .Where(item => item.GameId == gameId && item.Kind == GameItemKind.Chip && item.FaceValue != null)
            .OrderBy(item => item.FaceValue)
            .ToListAsync(cancellationToken);

    /// <summary>Creates the bank's system account the first time it is needed (it can never sign in).</summary>
    private async Task EnsureBankUserAsync(DateTime nowUtc, CancellationToken cancellationToken)
    {
        if (await database.Users.AnyAsync(user => user.Id == BankUserId, cancellationToken))
        {
            return;
        }

        database.Users.Add(new ApplicationUser
        {
            Id = BankUserId,
            UserName = "banca-fichas@system.invalid",
            NormalizedUserName = "BANCA-FICHAS@SYSTEM.INVALID",
            Email = "banca-fichas@system.invalid",
            NormalizedEmail = "BANCA-FICHAS@SYSTEM.INVALID",
            PlayerName = "Banca",
            NormalizedPlayerName = "BANCA",
            SecurityStamp = Guid.NewGuid().ToString(),
            LockoutEnabled = true,
            LockoutEnd = new DateTimeOffset(2999, 12, 31, 0, 0, 0, TimeSpan.Zero),
            ProfileVisibility = ProfileVisibilityScope.Private,
            LibraryVisibility = ProfileVisibilityScope.Private,
            InventoryVisibility = ProfileVisibilityScope.Private,
            FriendRequestPolicy = FriendRequestPolicy.Nobody,
            DeactivatedAtUtc = nowUtc
        });

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            database.ChangeTracker.Clear();
            if (!await database.Users.AnyAsync(user => user.Id == BankUserId, cancellationToken))
            {
                throw;
            }

            // Created concurrently by another request.
        }

        database.ChangeTracker.Clear();
    }

    private static bool IsValidKey(string? key) => !string.IsNullOrWhiteSpace(key) && key.Length <= 64;

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    private static ChipSessionResponse ToResponse(ChipTableSession session) => new(
        session.Id,
        session.UserId,
        session.TableKey,
        session.BuyInUnits,
        session.StackUnits,
        session.Status,
        new DateTimeOffset(DateTime.SpecifyKind(session.OpenedAtUtc, DateTimeKind.Utc)),
        session.ClosedAtUtc is { } closed ? new DateTimeOffset(DateTime.SpecifyKind(closed, DateTimeKind.Utc)) : null);
}
