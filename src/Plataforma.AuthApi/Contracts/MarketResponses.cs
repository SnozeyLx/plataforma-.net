using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Contracts;

/// <summary>A catalog item with its quote, store edition and market data.</summary>
/// <param name="ReferencePriceCents">Launch price charged by the store.</param>
/// <param name="CurrentPriceCents">Quote: median of recent player sales, or the launch price before any sale.</param>
/// <param name="HasMarketQuote">Whether the quote already comes from player sales.</param>
/// <param name="Change7dPercent">Quote change over 7 days.</param>
/// <param name="MaxSupply">Store edition size; <c>null</c> = unlimited.</param>
/// <param name="RemainingInStore">Copies the store can still sell; <c>null</c> = unlimited.</param>
/// <param name="LastSalePriceCents">Price of the latest player sale in the quote window.</param>
/// <param name="SalesInWindow">Player sales in the quote window.</param>
/// <param name="IsSoldInStore">Whether the store sells it right now (active and not sold out).</param>
public sealed record GameItemResponse(
    string Slug,
    string Name,
    string? Description,
    string Rarity,
    string? ImageUrl,
    string GameSlug,
    string GameTitle,
    int ReferencePriceCents,
    int CurrentPriceCents,
    bool HasMarketQuote,
    decimal Change7dPercent,
    int? MaxSupply,
    int? RemainingInStore,
    int? LastSalePriceCents,
    int SalesInWindow,
    bool IsSoldInStore,
    bool IsTradable,
    int? LowestListingCents,
    int ActiveListingCount,
    int OwnedCount);

/// <summary>One recorded reference value.</summary>
public sealed record ItemPricePointResponse(int PriceCents, string Reason, DateTimeOffset RecordedAtUtc);

/// <summary>An item with its value history.</summary>
public sealed record GameItemHistoryResponse(GameItemResponse Item, IReadOnlyList<ItemPricePointResponse> History);

/// <summary>One item copy in the player's inventory.</summary>
public sealed record InventoryItemResponse(
    Guid InventoryItemId,
    string ItemSlug,
    string ItemName,
    string Rarity,
    string? ImageUrl,
    string GameTitle,
    int CurrentValueCents,
    decimal Change7dPercent,
    int AcquiredPriceCents,
    string AcquisitionType,
    DateTimeOffset AcquiredAtUtc,
    InventoryItemStatus Status,
    bool IsTradable,
    Guid? ActiveListingId,
    int? ListingPriceCents);

/// <summary>The player's inventory and its total value.</summary>
public sealed record InventoryResponse(long TotalValueCents, int ItemCount, IReadOnlyList<InventoryItemResponse> Items);

/// <summary>A player-to-player sale offer.</summary>
public sealed record MarketListingResponse(
    Guid ListingId,
    string ItemSlug,
    string ItemName,
    string Rarity,
    string? ImageUrl,
    string GameTitle,
    int PriceCents,
    int CurrentPriceCents,
    int FeeCents,
    int SellerNetCents,
    string SellerName,
    bool IsOwnListing,
    MarketListingStatus Status,
    DateTimeOffset CreatedAtUtc);

/// <summary>Result of buying something with wallet balance.</summary>
public sealed record WalletPurchaseResponse(InventoryItemResponse Item, long BalanceCents);

/// <summary>Request body to list an inventory copy for sale.</summary>
public sealed record CreateListingRequest(Guid InventoryItemId, int PriceCents);

/// <summary>Request body to change an item's reference value (administrators).</summary>
public sealed record UpdateItemPriceRequest(int PriceCents);
