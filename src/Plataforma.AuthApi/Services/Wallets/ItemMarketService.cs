using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Contracts;
using Plataforma.Database;
using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Services.Wallets;

/// <summary>
/// Item catalog with values and history, player inventories, store item purchases and the player-to-player market.
/// </summary>
public interface IItemMarketService
{
    /// <summary>Lists active catalog items with current value, 7-day change and market data.</summary>
    Task<IReadOnlyList<GameItemResponse>> ListItemsAsync(Guid? viewerUserId, CancellationToken cancellationToken);

    /// <summary>Gets an item with its reference value history.</summary>
    Task<GameItemHistoryResponse?> GetItemHistoryAsync(Guid? viewerUserId, string slug, int days, CancellationToken cancellationToken);

    /// <summary>Gets the player's inventory with current values.</summary>
    Task<InventoryResponse> GetInventoryAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Buys a new copy from the store at the reference value, paying with the wallet.</summary>
    Task<ServiceResult<WalletPurchaseResponse>> BuyFromStoreAsync(Guid userId, string slug, CancellationToken cancellationToken);

    /// <summary>Buys several copies from the store at once (only chips can be bought in quantity).</summary>
    Task<ServiceResult<WalletPurchaseResponse>> BuyFromStoreAsync(Guid userId, string slug, int quantity, CancellationToken cancellationToken);

    /// <summary>
    /// Buys from the store with a client idempotency key (e.g. the <c>Idempotency-Key</c> header): repeating the
    /// same key (double click, retry after a timeout) returns the first purchase instead of buying again.
    /// </summary>
    Task<ServiceResult<WalletPurchaseResponse>> BuyFromStoreAsync(Guid userId, string slug, int quantity, string? idempotencyKey, CancellationToken cancellationToken);

    /// <summary>Lists active market listings, cheapest first.</summary>
    Task<IReadOnlyList<MarketListingResponse>> ListListingsAsync(Guid? viewerUserId, string? itemSlug, CancellationToken cancellationToken);

    /// <summary>Lists one inventory copy for sale.</summary>
    Task<ServiceResult<MarketListingResponse>> CreateListingAsync(Guid userId, Guid inventoryItemId, int priceCents, CancellationToken cancellationToken);

    /// <summary>Lists several free copies of the same item at the same unit price (one listing per copy).</summary>
    Task<ServiceResult<IReadOnlyList<MarketListingResponse>>> CreateBulkListingAsync(Guid userId, string itemSlug, int quantity, int priceCents, CancellationToken cancellationToken);

    /// <summary>Buys the cheapest listings of an item, one by one, up to a unit price.</summary>
    Task<ServiceResult<BulkMarketPurchaseResponse>> BuyCheapestAsync(Guid buyerUserId, string itemSlug, int quantity, int maxUnitPriceCents, CancellationToken cancellationToken);

    /// <summary>Withdraws the seller's listing and frees the copy.</summary>
    Task<ServiceResult<MarketListingResponse>> CancelListingAsync(Guid userId, Guid listingId, CancellationToken cancellationToken);

    /// <summary>Buys a listing with the wallet; the seller receives the price minus the platform fee.</summary>
    Task<ServiceResult<WalletPurchaseResponse>> BuyListingAsync(Guid buyerUserId, Guid listingId, CancellationToken cancellationToken);

    /// <summary>Changes an item's reference value and records it in the history (administrators).</summary>
    Task<ServiceResult<GameItemResponse>> UpdateReferencePriceAsync(string slug, int priceCents, Guid adminUserId, CancellationToken cancellationToken);
}

/// <inheritdoc />
public sealed class ItemMarketService(
    PlatformDbContext database,
    WalletLedger ledger,
    IOptions<WalletOptions> configuredWallet,
    TimeProvider timeProvider,
    ILogger<ItemMarketService> logger) : IItemMarketService
{
    /// <summary>Most copies bought or listed in one bulk operation.</summary>
    public const int MaxQuantityPerOperation = 500;

    private readonly WalletOptions rules = configuredWallet.Value;

    /// <inheritdoc />
    public async Task<IReadOnlyList<GameItemResponse>> ListItemsAsync(Guid? viewerUserId, CancellationToken cancellationToken)
    {
        var items = await LoadItemsAsync(item => item.Status == GameItemStatus.Active, cancellationToken);
        return await ToItemResponsesAsync(items, viewerUserId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<GameItemHistoryResponse?> GetItemHistoryAsync(
        Guid? viewerUserId,
        string slug,
        int days,
        CancellationToken cancellationToken)
    {
        var items = await LoadItemsAsync(item => item.Slug == slug, cancellationToken);
        if (items.Count == 0)
        {
            return null;
        }

        var item = items[0];
        var sinceUtc = timeProvider.GetUtcNow().UtcDateTime.AddDays(-Math.Clamp(days, 1, 365));
        var points = await database.GameItemPriceHistory
            .AsNoTracking()
            .Where(point => point.ItemId == item.Item.Id && point.RecordedAtUtc >= sinceUtc)
            .OrderBy(point => point.RecordedAtUtc)
            .ToListAsync(cancellationToken);

        // Include the value in force at the start of the window, so the chart starts at the right level.
        var opening = await database.GameItemPriceHistory
            .AsNoTracking()
            .Where(point => point.ItemId == item.Item.Id && point.RecordedAtUtc < sinceUtc)
            .OrderByDescending(point => point.RecordedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        if (opening is not null)
        {
            points.Insert(0, opening);
        }

        var response = (await ToItemResponsesAsync(items, viewerUserId, cancellationToken))[0];
        return new GameItemHistoryResponse(
            response,
            points.Select(point => new ItemPricePointResponse(point.PriceCents, point.Reason, AsUtc(point.RecordedAtUtc))).ToArray());
    }

    /// <inheritdoc />
    public async Task<InventoryResponse> GetInventoryAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await (
            from copy in database.UserInventoryItems.AsNoTracking()
            join item in database.GameItems.AsNoTracking() on copy.ItemId equals item.Id
            join game in database.Games.AsNoTracking() on item.GameId equals game.Id
            where copy.UserId == userId
            orderby item.Name, copy.AcquiredAtUtc
            select new { copy, item, GameTitle = game.Name })
            .ToListAsync(cancellationToken);

        var copyIds = rows.Select(row => row.copy.Id).ToArray();
        var listings = await database.MarketListings
            .AsNoTracking()
            .Where(listing => copyIds.Contains(listing.InventoryItemId) && listing.Status == MarketListingStatus.Active)
            .ToDictionaryAsync(listing => listing.InventoryItemId, cancellationToken);
        var changes = await GetChange7dAsync(rows.Select(row => row.item).DistinctBy(item => item.Id).ToArray(), cancellationToken);

        var items = rows.Select(row =>
        {
            listings.TryGetValue(row.copy.Id, out var listing);
            return new InventoryItemResponse(
                row.copy.Id,
                row.item.Slug,
                row.item.Name,
                row.item.Rarity,
                row.item.ImageUrl,
                row.GameTitle,
                row.item.CurrentPriceCents,
                changes.GetValueOrDefault(row.item.Id),
                row.copy.AcquiredPriceCents,
                row.copy.AcquisitionType,
                AsUtc(row.copy.AcquiredAtUtc),
                row.copy.Status,
                row.item.IsTradable && row.item.Status == GameItemStatus.Active,
                listing?.Id,
                listing?.PriceCents,
                row.item.Kind,
                row.item.FaceValue);
        }).ToArray();

        return new InventoryResponse(items.Sum(item => (long)item.CurrentValueCents), items.Length, items);
    }

    /// <inheritdoc />
    public Task<ServiceResult<WalletPurchaseResponse>> BuyFromStoreAsync(Guid userId, string slug, CancellationToken cancellationToken) =>
        BuyFromStoreAsync(userId, slug, 1, cancellationToken);

    /// <inheritdoc />
    public Task<ServiceResult<WalletPurchaseResponse>> BuyFromStoreAsync(Guid userId, string slug, int quantity, CancellationToken cancellationToken) =>
        BuyFromStoreAsync(userId, slug, quantity, null, cancellationToken);

    /// <inheritdoc />
    public async Task<ServiceResult<WalletPurchaseResponse>> BuyFromStoreAsync(
        Guid userId,
        string slug,
        int quantity,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (idempotencyKey is not null && !IsValidIdempotencyKey(idempotencyKey))
        {
            return ServiceResult<WalletPurchaseResponse>.Fail(ServiceResultStatus.ValidationFailed, "Idempotency-Key inválida (até 64 letras, números, - ou _).");
        }

        var ledgerKey = idempotencyKey is null ? null : $"item-purchase:{userId:N}:{idempotencyKey}";
        if (ledgerKey is not null && await FindRepeatedPurchaseAsync(userId, ledgerKey, cancellationToken) is { } repeated)
        {
            return repeated;
        }

        var item = await database.GameItems.AsNoTracking().SingleOrDefaultAsync(entry => entry.Slug == slug, cancellationToken);
        if (item is null || item.Status != GameItemStatus.Active || !item.IsSoldInStore)
        {
            return ServiceResult<WalletPurchaseResponse>.Fail(ServiceResultStatus.NotFound, "Este item não está à venda na loja.");
        }

        if (quantity < 1 || quantity > MaxQuantityPerOperation || (quantity > 1 && item.Kind != GameItemKind.Chip))
        {
            return ServiceResult<WalletPurchaseResponse>.Fail(
                ServiceResultStatus.ValidationFailed,
                item.Kind == GameItemKind.Chip ? $"Compre entre 1 e {MaxQuantityPerOperation} fichas por vez." : "Este item é vendido uma unidade por vez.");
        }

        if (item.Kind is GameItemKind.Character or GameItemKind.Victory or GameItemKind.Outfit or GameItemKind.TableAnimation
            && await database.UserInventoryItems.AsNoTracking().AnyAsync(copy => copy.UserId == userId && copy.ItemId == item.Id, cancellationToken))
        {
            return ServiceResult<WalletPurchaseResponse>.Fail(
                ServiceResultStatus.Conflict,
                item.Kind switch
                {
                    GameItemKind.Character => "Você já tem este personagem.",
                    GameItemKind.Outfit => "Você já tem esta roupa.",
                    GameItemKind.TableAnimation => "Você já tem esta animação de mesa.",
                    _ => "Você já tem esta animação de vitória.",
                });
        }

        if (item.MaxSupply is { } supply && item.StoreSoldCount + quantity > supply)
        {
            return ServiceResult<WalletPurchaseResponse>.Fail(
                ServiceResultStatus.Conflict,
                item.StoreSoldCount >= supply
                    ? "Esgotado na loja. Procure este item no mercado entre jogadores."
                    : $"A loja só tem mais {supply - item.StoreSoldCount} unidade(s) deste item.");
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var copies = Enumerable.Range(0, quantity).Select(_ => new UserInventoryItem
        {
            UserId = userId,
            ItemId = item.Id,
            Status = InventoryItemStatus.Owned,
            AcquisitionType = "StorePurchase",
            AcquiredPriceCents = item.ReferencePriceCents,
            AcquiredAtUtc = nowUtc
        }).ToList();
        var totalCents = (long)item.ReferencePriceCents * quantity;

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

        // Claim the units of the edition first: concurrent buyers can never exceed MaxSupply.
        var claimed = await database.GameItems
            .Where(entry => entry.Id == item.Id && (entry.MaxSupply == null || entry.StoreSoldCount + quantity <= entry.MaxSupply))
            .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.StoreSoldCount, entry => entry.StoreSoldCount + quantity), cancellationToken);
        if (claimed == 0)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return ServiceResult<WalletPurchaseResponse>.Fail(ServiceResultStatus.Conflict, "Esgotado na loja. Procure este item no mercado entre jogadores.");
        }

        var description = quantity == 1 ? $"Item da loja: {item.Name}" : $"Item da loja: {quantity}x {item.Name}";
        LedgerPostResult posted;
        try
        {
            posted = await ledger.PostAsync(
                new LedgerEntry(userId, WalletTransactionType.ItemPurchase, -totalCents, description, ledgerKey ?? $"item-purchase:{copies[0].Id}", "InventoryItem", copies[0].Id),
                cancellationToken);
        }
        catch (DbUpdateException) when (ledgerKey is not null)
        {
            // The same key was being bought at this very moment and won: undo this one (stock included).
            await transaction.RollbackAsync(CancellationToken.None);
            database.ChangeTracker.Clear();
            return await FindRepeatedPurchaseAsync(userId, ledgerKey, cancellationToken)
                ?? ServiceResult<WalletPurchaseResponse>.Fail(ServiceResultStatus.Conflict, "Compra repetida; atualize a página.");
        }

        if (posted.Status == LedgerPostStatus.AlreadyApplied && ledgerKey is not null)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            database.ChangeTracker.Clear();
            return await FindRepeatedPurchaseAsync(userId, ledgerKey, cancellationToken)
                ?? ServiceResult<WalletPurchaseResponse>.Fail(ServiceResultStatus.Conflict, "Compra repetida; atualize a página.");
        }

        if (posted.Status == LedgerPostStatus.InsufficientFunds)
        {
            // Rolling back also returns the claimed units to the store.
            await transaction.RollbackAsync(CancellationToken.None);
            return ServiceResult<WalletPurchaseResponse>.Fail(
                ServiceResultStatus.InsufficientFunds,
                $"Saldo insuficiente: o total é {StorePricing.FormatBrl(totalCents)} e você tem {StorePricing.FormatBrl(posted.BalanceCents)}.");
        }

        database.UserInventoryItems.AddRange(copies);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ServiceResult<WalletPurchaseResponse>.Created(
            new WalletPurchaseResponse(await LoadInventoryItemAsync(copies[0].Id, cancellationToken), posted.BalanceCents, quantity));
    }

    /// <summary>The purchase already made with this key, answered again (200 instead of 201).</summary>
    private async Task<ServiceResult<WalletPurchaseResponse>?> FindRepeatedPurchaseAsync(Guid userId, string ledgerKey, CancellationToken cancellationToken)
    {
        var entry = await database.WalletTransactions.AsNoTracking()
            .Where(transaction => transaction.UserId == userId && transaction.IdempotencyKey == ledgerKey)
            .Select(transaction => new { transaction.ReferenceId })
            .SingleOrDefaultAsync(cancellationToken);
        if (entry?.ReferenceId is not { } firstCopyId)
        {
            return null;
        }

        var first = await database.UserInventoryItems.AsNoTracking()
            .Where(copy => copy.Id == firstCopyId)
            .Select(copy => new { copy.ItemId, copy.AcquiredAtUtc })
            .SingleAsync(cancellationToken);
        var quantity = await database.UserInventoryItems.AsNoTracking().CountAsync(
            copy => copy.ItemId == first.ItemId && copy.AcquiredAtUtc == first.AcquiredAtUtc && copy.AcquisitionType == "StorePurchase"
                && (copy.UserId == userId || copy.Id == firstCopyId),
            cancellationToken);
        return ServiceResult<WalletPurchaseResponse>.Ok(new WalletPurchaseResponse(
            await LoadInventoryItemAsync(firstCopyId, cancellationToken),
            await ledger.ReadBalanceAsync(userId, cancellationToken),
            Math.Max(1, quantity)));
    }

    private static bool IsValidIdempotencyKey(string key) =>
        key.Length is > 0 and <= 64 && key.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    /// <inheritdoc />
    public async Task<ServiceResult<IReadOnlyList<MarketListingResponse>>> CreateBulkListingAsync(
        Guid userId,
        string itemSlug,
        int quantity,
        int priceCents,
        CancellationToken cancellationToken)
    {
        if (quantity < 1 || quantity > MaxQuantityPerOperation)
        {
            return ServiceResult<IReadOnlyList<MarketListingResponse>>.Fail(ServiceResultStatus.ValidationFailed, $"Anuncie entre 1 e {MaxQuantityPerOperation} unidades por vez.");
        }

        var item = await database.GameItems.AsNoTracking().SingleOrDefaultAsync(entry => entry.Slug == itemSlug, cancellationToken);
        if (item is null)
        {
            return ServiceResult<IReadOnlyList<MarketListingResponse>>.Fail(ServiceResultStatus.NotFound, "Item não encontrado.");
        }

        var copyIds = await database.UserInventoryItems.AsNoTracking()
            .Where(copy => copy.UserId == userId && copy.ItemId == item.Id && copy.Status == InventoryItemStatus.Owned)
            .OrderBy(copy => copy.AcquiredAtUtc)
            .Select(copy => copy.Id)
            .Take(quantity)
            .ToListAsync(cancellationToken);
        if (copyIds.Count < quantity)
        {
            return ServiceResult<IReadOnlyList<MarketListingResponse>>.Fail(
                ServiceResultStatus.ValidationFailed,
                $"Você tem só {copyIds.Count} unidade(s) livre(s) de {item.Name} (as que estão na mesa ou já anunciadas não contam).");
        }

        var created = new List<MarketListingResponse>(quantity);
        foreach (var copyId in copyIds)
        {
            var result = await CreateListingAsync(userId, copyId, priceCents, cancellationToken);
            if (result.Value is null)
            {
                // The first failure (price bounds, limit) stops here; what was listed stays listed.
                return created.Count == 0
                    ? ServiceResult<IReadOnlyList<MarketListingResponse>>.Fail(result.Status, result.Error ?? "Não foi possível anunciar.")
                    : ServiceResult<IReadOnlyList<MarketListingResponse>>.Created(created);
            }

            created.Add(result.Value);
        }

        return ServiceResult<IReadOnlyList<MarketListingResponse>>.Created(created);
    }

    /// <inheritdoc />
    public async Task<ServiceResult<BulkMarketPurchaseResponse>> BuyCheapestAsync(
        Guid buyerUserId,
        string itemSlug,
        int quantity,
        int maxUnitPriceCents,
        CancellationToken cancellationToken)
    {
        if (quantity < 1 || quantity > MaxQuantityPerOperation || maxUnitPriceCents < 1)
        {
            return ServiceResult<BulkMarketPurchaseResponse>.Fail(ServiceResultStatus.ValidationFailed, $"Compre entre 1 e {MaxQuantityPerOperation} unidades por vez.");
        }

        var candidates = await (
            from listing in database.MarketListings.AsNoTracking()
            join item in database.GameItems.AsNoTracking() on listing.ItemId equals item.Id
            where item.Slug == itemSlug
                && listing.Status == MarketListingStatus.Active
                && listing.SellerUserId != buyerUserId
                && listing.PriceCents <= maxUnitPriceCents
            orderby listing.PriceCents, listing.CreatedAtUtc
            select listing.Id)
            .Take(quantity * 2)
            .ToListAsync(cancellationToken);

        var bought = 0;
        long spent = 0;
        long? balance = null;
        string? lastError = null;
        var lastStatus = ServiceResultStatus.Conflict;
        foreach (var listingId in candidates)
        {
            if (bought == quantity)
            {
                break;
            }

            database.ChangeTracker.Clear();
            var result = await BuyListingAsync(buyerUserId, listingId, cancellationToken);
            if (result.Value is not null)
            {
                bought++;
                spent += result.Value.Item.AcquiredPriceCents;
                balance = result.Value.BalanceCents;
                continue;
            }

            lastError = result.Error;
            lastStatus = result.Status;
            if (result.Status == ServiceResultStatus.InsufficientFunds)
            {
                break;
            }
        }

        if (bought == 0)
        {
            return ServiceResult<BulkMarketPurchaseResponse>.Fail(
                candidates.Count == 0 ? ServiceResultStatus.Conflict : lastStatus,
                candidates.Count == 0 ? "Nenhum anúncio até esse preço agora." : lastError ?? "Não foi possível comprar.");
        }

        return ServiceResult<BulkMarketPurchaseResponse>.Ok(new BulkMarketPurchaseResponse(quantity, bought, spent, balance ?? 0));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MarketListingResponse>> ListListingsAsync(
        Guid? viewerUserId,
        string? itemSlug,
        CancellationToken cancellationToken)
    {
        var query =
            from listing in database.MarketListings.AsNoTracking()
            join item in database.GameItems.AsNoTracking() on listing.ItemId equals item.Id
            join game in database.Games.AsNoTracking() on item.GameId equals game.Id
            join seller in database.Users.AsNoTracking() on listing.SellerUserId equals seller.Id
            where listing.Status == MarketListingStatus.Active
            select new { listing, item, GameTitle = game.Name, seller.PlayerName };
        if (!string.IsNullOrWhiteSpace(itemSlug))
        {
            query = query.Where(row => row.item.Slug == itemSlug);
        }

        var rows = await query
            .OrderBy(row => row.listing.PriceCents)
            .ThenBy(row => row.listing.CreatedAtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);
        return rows.Select(row => ToListingResponse(row.listing, row.item, row.GameTitle, row.PlayerName, viewerUserId)).ToArray();
    }

    /// <inheritdoc />
    public async Task<ServiceResult<MarketListingResponse>> CreateListingAsync(
        Guid userId,
        Guid inventoryItemId,
        int priceCents,
        CancellationToken cancellationToken)
    {
        var row = await (
            from copy in database.UserInventoryItems.AsNoTracking()
            join item in database.GameItems.AsNoTracking() on copy.ItemId equals item.Id
            join game in database.Games.AsNoTracking() on item.GameId equals game.Id
            where copy.Id == inventoryItemId && copy.UserId == userId
            select new { copy, item, GameTitle = game.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return ServiceResult<MarketListingResponse>.Fail(ServiceResultStatus.NotFound, "Item não encontrado no seu inventário.");
        }

        if (!row.item.IsTradable || row.item.Status != GameItemStatus.Active)
        {
            return ServiceResult<MarketListingResponse>.Fail(ServiceResultStatus.ValidationFailed, "Este item não pode ser negociado.");
        }

        // Price bounds around the reference value make it harder to move money between accounts through fake sales.
        var quote = row.item.CurrentPriceCents;
        var minPrice = (int)Math.Ceiling(quote * rules.ListingMinPercentOfReference / 100.0);
        var maxPrice = (int)Math.Floor(quote * rules.ListingMaxPercentOfReference / 100.0);
        if (priceCents < Math.Max(1, minPrice) || priceCents > maxPrice)
        {
            return ServiceResult<MarketListingResponse>.Fail(
                ServiceResultStatus.ValidationFailed,
                $"O preço deve ficar entre {StorePricing.FormatBrl(minPrice)} e {StorePricing.FormatBrl(maxPrice)} (cotação atual: {StorePricing.FormatBrl(quote)}).");
        }

        if (row.copy.Status == InventoryItemStatus.InPlay)
        {
            return ServiceResult<MarketListingResponse>.Fail(ServiceResultStatus.Conflict, "Esta ficha está em jogo numa mesa. Saia da mesa para anunciar.");
        }

        // Chips are sold in bulk, so they do not count toward the per-player listing limit.
        var activeListings = row.item.Kind == GameItemKind.Chip
            ? 0
            : await (
                from active in database.MarketListings
                join listedItem in database.GameItems on active.ItemId equals listedItem.Id
                where active.SellerUserId == userId && active.Status == MarketListingStatus.Active && listedItem.Kind != GameItemKind.Chip
                select active.Id)
                .CountAsync(cancellationToken);
        if (activeListings >= rules.MaxActiveListingsPerUser)
        {
            return ServiceResult<MarketListingResponse>.Fail(
                ServiceResultStatus.ValidationFailed,
                $"Você já tem {rules.MaxActiveListingsPerUser} anúncios ativos. Cancele um para anunciar outro.");
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var listing = new MarketListing
        {
            InventoryItemId = inventoryItemId,
            ItemId = row.item.Id,
            SellerUserId = userId,
            PriceCents = priceCents,
            Status = MarketListingStatus.Active,
            CreatedAtUtc = nowUtc
        };

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var reserved = await database.UserInventoryItems
            .Where(copy => copy.Id == inventoryItemId && copy.UserId == userId && copy.Status == InventoryItemStatus.Owned)
            .ExecuteUpdateAsync(setters => setters.SetProperty(copy => copy.Status, InventoryItemStatus.Listed), cancellationToken);
        if (reserved == 0)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return ServiceResult<MarketListingResponse>.Fail(ServiceResultStatus.Conflict, "Este item já está anunciado.");
        }

        database.MarketListings.Add(listing);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var sellerName = await database.Users.AsNoTracking().Where(user => user.Id == userId).Select(user => user.PlayerName).SingleOrDefaultAsync(cancellationToken);
        return ServiceResult<MarketListingResponse>.Created(ToListingResponse(listing, row.item, row.GameTitle, sellerName, userId));
    }

    /// <inheritdoc />
    public async Task<ServiceResult<MarketListingResponse>> CancelListingAsync(Guid userId, Guid listingId, CancellationToken cancellationToken)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var listing = await database.MarketListings.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.Id == listingId && entry.SellerUserId == userId, cancellationToken);
        if (listing is null)
        {
            return ServiceResult<MarketListingResponse>.Fail(ServiceResultStatus.NotFound, "Anúncio não encontrado.");
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var cancelled = await database.MarketListings
            .Where(entry => entry.Id == listingId && entry.SellerUserId == userId && entry.Status == MarketListingStatus.Active)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, MarketListingStatus.Cancelled)
                    .SetProperty(entry => entry.CancelledAtUtc, nowUtc),
                cancellationToken);
        if (cancelled == 0)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return ServiceResult<MarketListingResponse>.Fail(ServiceResultStatus.Conflict, "Este anúncio já foi vendido ou cancelado.");
        }

        await database.UserInventoryItems
            .Where(copy => copy.Id == listing.InventoryItemId && copy.UserId == userId && copy.Status == InventoryItemStatus.Listed)
            .ExecuteUpdateAsync(setters => setters.SetProperty(copy => copy.Status, InventoryItemStatus.Owned), cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ServiceResult<MarketListingResponse>.Ok(await LoadListingResponseAsync(listingId, userId, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<ServiceResult<WalletPurchaseResponse>> BuyListingAsync(Guid buyerUserId, Guid listingId, CancellationToken cancellationToken)
    {
        var row = await (
            from listing in database.MarketListings.AsNoTracking()
            join item in database.GameItems.AsNoTracking() on listing.ItemId equals item.Id
            where listing.Id == listingId
            select new { listing, item })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null || row.listing.Status != MarketListingStatus.Active)
        {
            return ServiceResult<WalletPurchaseResponse>.Fail(ServiceResultStatus.Conflict, "Este anúncio não está mais disponível.");
        }

        if (row.listing.SellerUserId == buyerUserId)
        {
            return ServiceResult<WalletPurchaseResponse>.Fail(ServiceResultStatus.ValidationFailed, "Você não pode comprar o seu próprio anúncio.");
        }

        if (!row.item.IsTradable || row.item.Status != GameItemStatus.Active)
        {
            return ServiceResult<WalletPurchaseResponse>.Fail(ServiceResultStatus.Conflict, "Este item não pode mais ser negociado.");
        }

        var price = row.listing.PriceCents;
        var fee = StorePricing.GetMarketFeeCents(price, rules.MarketFeePercent);
        var sellerNet = price - fee;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

        // 1. Claim the listing: only one buyer can move it out of Active.
        var claimed = await database.MarketListings
            .Where(entry => entry.Id == listingId && entry.Status == MarketListingStatus.Active)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.Status, MarketListingStatus.Sold)
                    .SetProperty(entry => entry.BuyerUserId, buyerUserId)
                    .SetProperty(entry => entry.FeeCents, fee)
                    .SetProperty(entry => entry.SoldAtUtc, nowUtc),
                cancellationToken);
        if (claimed == 0)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return ServiceResult<WalletPurchaseResponse>.Fail(ServiceResultStatus.Conflict, "Este anúncio acabou de ser vendido ou cancelado.");
        }

        // 2. Debit the buyer.
        var paid = await ledger.PostAsync(
            new LedgerEntry(buyerUserId, WalletTransactionType.MarketPurchase, -price, $"Mercado: {row.item.Name}", $"market-buy:{listingId}", "MarketListing", listingId),
            cancellationToken);
        if (paid.Status == LedgerPostStatus.InsufficientFunds)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            database.ChangeTracker.Clear();
            return ServiceResult<WalletPurchaseResponse>.Fail(
                ServiceResultStatus.InsufficientFunds,
                $"Saldo insuficiente: o item custa {StorePricing.FormatBrl(price)} e você tem {StorePricing.FormatBrl(paid.BalanceCents)}.");
        }

        // 3. Move the copy to the buyer (only if the seller still holds it listed).
        var moved = await database.UserInventoryItems
            .Where(copy => copy.Id == row.listing.InventoryItemId
                && copy.UserId == row.listing.SellerUserId
                && copy.Status == InventoryItemStatus.Listed)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(copy => copy.UserId, buyerUserId)
                    .SetProperty(copy => copy.Status, InventoryItemStatus.Owned)
                    .SetProperty(copy => copy.AcquisitionType, "MarketPurchase")
                    .SetProperty(copy => copy.AcquiredPriceCents, price)
                    .SetProperty(copy => copy.AcquiredAtUtc, nowUtc),
                cancellationToken);
        if (moved == 0)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            database.ChangeTracker.Clear();
            logger.LogError("Listing {ListingId} was active but its copy {CopyId} was not listed by the seller.", listingId, row.listing.InventoryItemId);
            return ServiceResult<WalletPurchaseResponse>.Fail(ServiceResultStatus.Conflict, "Este anúncio não está mais disponível.");
        }

        // 4. Pay the seller, minus the platform fee.
        if (sellerNet > 0)
        {
            await ledger.PostAsync(
                new LedgerEntry(row.listing.SellerUserId, WalletTransactionType.MarketSale, sellerNet, $"Venda no mercado: {row.item.Name}", $"market-sale:{listingId}", "MarketListing", listingId, fee),
                cancellationToken);
        }

        database.UserNotifications.Add(new UserNotification
        {
            UserId = row.listing.SellerUserId,
            Type = NotificationType.Market,
            Title = "Item vendido",
            Body = $"{row.item.Name} foi vendido por {StorePricing.FormatBrl(price)}. Você recebeu {StorePricing.FormatBrl(sellerNet)} (taxa de {rules.MarketFeePercent}%).",
            ActionPath = "/carteira",
            CreatedAtUtc = nowUtc
        });
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await RefreshMarketQuoteAsync(row.item, nowUtc);

        logger.LogInformation(
            "Listing {ListingId} sold to {BuyerId} for {Price} cents (fee {Fee}).",
            listingId,
            buyerUserId,
            price,
            fee);
        return ServiceResult<WalletPurchaseResponse>.Ok(
            new WalletPurchaseResponse(await LoadInventoryItemAsync(row.listing.InventoryItemId, cancellationToken), paid.BalanceCents));
    }

    /// <inheritdoc />
    public async Task<ServiceResult<GameItemResponse>> UpdateReferencePriceAsync(
        string slug,
        int priceCents,
        Guid adminUserId,
        CancellationToken cancellationToken)
    {
        if (priceCents <= 0)
        {
            return ServiceResult<GameItemResponse>.Fail(ServiceResultStatus.ValidationFailed, "O valor deve ser maior que zero.");
        }

        var item = await database.GameItems.SingleOrDefaultAsync(entry => entry.Slug == slug, cancellationToken);
        if (item is null)
        {
            return ServiceResult<GameItemResponse>.Fail(ServiceResultStatus.NotFound, "Item não encontrado.");
        }

        if (item.ReferencePriceCents != priceCents)
        {
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            item.ReferencePriceCents = priceCents;
            item.UpdatedAtUtc = nowUtc;

            // The history is the quote's history: the launch price only drives it until players start trading.
            if (item.MarketPriceCents is null)
            {
                database.GameItemPriceHistory.Add(new GameItemPriceHistory
                {
                    ItemId = item.Id,
                    PriceCents = priceCents,
                    Reason = "AdminUpdate",
                    ChangedByUserId = adminUserId,
                    RecordedAtUtc = nowUtc
                });
            }
            await database.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Item {Slug} reference value set to {Price} cents by {AdminId}.", slug, priceCents, adminUserId);
        }

        var items = await LoadItemsAsync(entry => entry.Id == item.Id, cancellationToken);
        return ServiceResult<GameItemResponse>.Ok((await ToItemResponsesAsync(items, null, cancellationToken))[0]);
    }

    private async Task<List<(GameItem Item, string GameSlug, string GameTitle)>> LoadItemsAsync(
        System.Linq.Expressions.Expression<Func<GameItem, bool>> filter,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from item in database.GameItems.AsNoTracking().Where(filter)
            join game in database.Games.AsNoTracking() on item.GameId equals game.Id
            orderby item.Name
            select new { item, game.Slug, game.Name })
            .ToListAsync(cancellationToken);
        return rows.Select(row => (row.item, row.Slug, row.Name)).ToList();
    }

    private async Task<IReadOnlyList<GameItemResponse>> ToItemResponsesAsync(
        IReadOnlyList<(GameItem Item, string GameSlug, string GameTitle)> items,
        Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        var itemIds = items.Select(entry => entry.Item.Id).ToArray();
        var changes = await GetChange7dAsync(items.Select(entry => entry.Item).ToArray(), cancellationToken);
        var listings = await database.MarketListings
            .AsNoTracking()
            .Where(listing => itemIds.Contains(listing.ItemId) && listing.Status == MarketListingStatus.Active)
            .GroupBy(listing => listing.ItemId)
            .Select(group => new { ItemId = group.Key, Lowest = group.Min(listing => listing.PriceCents), Count = group.Count() })
            .ToDictionaryAsync(entry => entry.ItemId, cancellationToken);
        var owned = viewerUserId is { } viewer
            ? await database.UserInventoryItems
                .AsNoTracking()
                .Where(copy => copy.UserId == viewer && itemIds.Contains(copy.ItemId))
                .GroupBy(copy => copy.ItemId)
                .Select(group => new { ItemId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(entry => entry.ItemId, entry => entry.Count, cancellationToken)
            : [];
        var sinceUtc = timeProvider.GetUtcNow().UtcDateTime.AddDays(-rules.MarketQuoteWindowDays);
        var sales = await database.MarketListings
            .AsNoTracking()
            .Where(listing => itemIds.Contains(listing.ItemId) && listing.Status == MarketListingStatus.Sold && listing.SoldAtUtc >= sinceUtc)
            .Select(listing => new { listing.ItemId, listing.PriceCents, listing.SoldAtUtc })
            .ToListAsync(cancellationToken);

        return items.Select(entry =>
        {
            listings.TryGetValue(entry.Item.Id, out var market);
            var itemSales = sales.Where(sale => sale.ItemId == entry.Item.Id).OrderByDescending(sale => sale.SoldAtUtc).ToList();
            int? remaining = entry.Item.MaxSupply is { } supply ? Math.Max(0, supply - entry.Item.StoreSoldCount) : null;
            return new GameItemResponse(
                entry.Item.Slug,
                entry.Item.Name,
                entry.Item.Description,
                entry.Item.Rarity,
                entry.Item.ImageUrl,
                entry.GameSlug,
                entry.GameTitle,
                entry.Item.ReferencePriceCents,
                entry.Item.CurrentPriceCents,
                entry.Item.MarketPriceCents is not null,
                changes.GetValueOrDefault(entry.Item.Id),
                entry.Item.MaxSupply,
                remaining,
                itemSales.FirstOrDefault()?.PriceCents,
                itemSales.Count,
                entry.Item.IsSoldInStore && entry.Item.Status == GameItemStatus.Active && remaining is not 0,
                entry.Item.IsTradable && entry.Item.Status == GameItemStatus.Active,
                market?.Lowest,
                market?.Count ?? 0,
                owned.GetValueOrDefault(entry.Item.Id),
                entry.Item.Kind,
                entry.Item.FaceValue);
        }).ToArray();
    }

    /// <summary>
    /// Recomputes the market quote after a sale: the median of the latest sales in the window (this sale included).
    /// The median ignores isolated outliers, so one sale at an absurd price barely moves the quote.
    /// </summary>
    /// <summary>
    /// Recomputes the item's market quote after a sale is committed. The item row is locked before the recent
    /// sales are read, so of two sales finishing together the later writer always sees both: the stored quote
    /// cannot go back to a median that misses a sale. Best effort: the sale itself is already done.
    /// </summary>
    private async Task RefreshMarketQuoteAsync(GameItem item, DateTime nowUtc)
    {
        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(CancellationToken.None);
            await database.GameItems
                .Where(entry => entry.Id == item.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.UpdatedAtUtc, entry => entry.UpdatedAtUtc), CancellationToken.None);
            await UpdateMarketQuoteAsync(item, nowUtc, CancellationToken.None);
            await database.SaveChangesAsync(CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            database.ChangeTracker.Clear();
            logger.LogWarning(exception, "Could not refresh the market quote of item {ItemId}.", item.Id);
        }
    }

    private async Task UpdateMarketQuoteAsync(GameItem item, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var sinceUtc = nowUtc.AddDays(-rules.MarketQuoteWindowDays);
        var prices = await database.MarketListings
            .AsNoTracking()
            .Where(listing => listing.ItemId == item.Id
                && listing.Status == MarketListingStatus.Sold
                && listing.SoldAtUtc >= sinceUtc)
            .OrderByDescending(listing => listing.SoldAtUtc)
            .Take(rules.MarketQuoteSampleSize)
            .Select(listing => listing.PriceCents)
            .ToListAsync(cancellationToken);
        if (prices.Count == 0)
        {
            return;
        }

        var quote = Median(prices);
        var current = await database.GameItems.AsNoTracking()
            .Where(entry => entry.Id == item.Id)
            .Select(entry => entry.MarketPriceCents)
            .SingleAsync(cancellationToken);
        if (current == quote)
        {
            return;
        }

        await database.GameItems
            .Where(entry => entry.Id == item.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(entry => entry.MarketPriceCents, quote)
                    .SetProperty(entry => entry.UpdatedAtUtc, nowUtc),
                cancellationToken);
        database.GameItemPriceHistory.Add(new GameItemPriceHistory
        {
            ItemId = item.Id,
            PriceCents = quote,
            Reason = "MarketSale",
            RecordedAtUtc = nowUtc
        });
    }

    /// <summary>Median in cents; for an even count, the half-up average of the two middle values.</summary>
    internal static int Median(IReadOnlyList<int> values)
    {
        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1
            ? sorted[middle]
            : (int)(((long)sorted[middle - 1] + sorted[middle] + 1) / 2);
    }

    /// <summary>
    /// Percentage change between the value in force 7 days ago (or the first recorded value, for newer items)
    /// and the current reference value, with one decimal.
    /// </summary>
    private async Task<Dictionary<Guid, decimal>> GetChange7dAsync(IReadOnlyList<GameItem> items, CancellationToken cancellationToken)
    {
        var itemIds = items.Select(item => item.Id).ToArray();
        var cutoffUtc = timeProvider.GetUtcNow().UtcDateTime.AddDays(-7);
        // Per item only the baseline is needed: the last point at or before the cutoff or, for a newer item, its
        // first point. Find those dates by aggregation and load just those rows; the history grows with every sale.
        var lastBefore = await database.GameItemPriceHistory
            .AsNoTracking()
            .Where(point => itemIds.Contains(point.ItemId) && point.RecordedAtUtc <= cutoffUtc)
            .GroupBy(point => point.ItemId)
            .Select(group => new { ItemId = group.Key, At = group.Max(point => point.RecordedAtUtc) })
            .ToListAsync(cancellationToken);
        var firstAfter = await database.GameItemPriceHistory
            .AsNoTracking()
            .Where(point => itemIds.Contains(point.ItemId) && point.RecordedAtUtc > cutoffUtc)
            .GroupBy(point => point.ItemId)
            .Select(group => new { ItemId = group.Key, At = group.Min(point => point.RecordedAtUtc) })
            .ToListAsync(cancellationToken);
        var baselineAt = firstAfter.ToDictionary(entry => entry.ItemId, entry => entry.At);
        foreach (var entry in lastBefore)
        {
            baselineAt[entry.ItemId] = entry.At;
        }

        var result = new Dictionary<Guid, decimal>();
        if (baselineAt.Count == 0)
        {
            return result;
        }

        var baselineTimes = baselineAt.Values.Distinct().ToArray();
        var baselineRows = await database.GameItemPriceHistory
            .AsNoTracking()
            .Where(point => itemIds.Contains(point.ItemId) && baselineTimes.Contains(point.RecordedAtUtc))
            .Select(point => new { point.Id, point.ItemId, point.PriceCents, point.RecordedAtUtc })
            .ToListAsync(cancellationToken);
        var baselines = baselineRows
            .Where(point => baselineAt.TryGetValue(point.ItemId, out var at) && point.RecordedAtUtc == at)
            .GroupBy(point => point.ItemId)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(point => point.Id).First().PriceCents);

        foreach (var item in items)
        {
            if (baselines.TryGetValue(item.Id, out var baselinePrice) && baselinePrice > 0)
            {
                result[item.Id] = Math.Round((item.CurrentPriceCents - baselinePrice) * 100m / baselinePrice, 1);
            }
        }

        return result;
    }

    private async Task<InventoryItemResponse> LoadInventoryItemAsync(Guid copyId, CancellationToken cancellationToken)
    {
        var userId = await database.UserInventoryItems.AsNoTracking().Where(copy => copy.Id == copyId).Select(copy => copy.UserId).SingleAsync(cancellationToken);
        return (await GetInventoryAsync(userId, cancellationToken)).Items.Single(item => item.InventoryItemId == copyId);
    }

    private async Task<MarketListingResponse> LoadListingResponseAsync(Guid listingId, Guid viewerUserId, CancellationToken cancellationToken)
    {
        var row = await (
            from listing in database.MarketListings.AsNoTracking()
            join item in database.GameItems.AsNoTracking() on listing.ItemId equals item.Id
            join game in database.Games.AsNoTracking() on item.GameId equals game.Id
            join seller in database.Users.AsNoTracking() on listing.SellerUserId equals seller.Id
            where listing.Id == listingId
            select new { listing, item, GameTitle = game.Name, seller.PlayerName })
            .SingleAsync(cancellationToken);
        return ToListingResponse(row.listing, row.item, row.GameTitle, row.PlayerName, viewerUserId);
    }

    private MarketListingResponse ToListingResponse(MarketListing listing, GameItem item, string gameTitle, string? sellerName, Guid? viewerUserId)
    {
        var fee = listing.FeeCents ?? StorePricing.GetMarketFeeCents(listing.PriceCents, rules.MarketFeePercent);
        return new MarketListingResponse(
            listing.Id,
            item.Slug,
            item.Name,
            item.Rarity,
            item.ImageUrl,
            gameTitle,
            listing.PriceCents,
            item.CurrentPriceCents,
            fee,
            listing.PriceCents - fee,
            string.IsNullOrWhiteSpace(sellerName) ? "Jogador" : sellerName,
            viewerUserId == listing.SellerUserId,
            listing.Status,
            AsUtc(listing.CreatedAtUtc));
    }

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
