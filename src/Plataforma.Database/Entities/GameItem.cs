namespace Plataforma.Database.Entities;

/// <summary>
/// Availability of a catalog item.
/// </summary>
public enum GameItemStatus
{
    /// <summary>The item can be bought and traded.</summary>
    Active = 0,

    /// <summary>The item is no longer sold or traded; existing copies stay in inventories.</summary>
    Retired = 1
}

/// <summary>
/// What kind of thing an item is.
/// </summary>
public enum GameItemKind
{
    /// <summary>A cosmetic or equipment item.</summary>
    Cosmetic = 0,

    /// <summary>A table chip: worth <see cref="GameItem.FaceValue"/> units at chip tables.</summary>
    Chip = 1,

    /// <summary>A playable character (comes with its own outfit); a player only needs one copy.</summary>
    Character = 2,

    /// <summary>A victory animation (emote) for a game; a player only needs one copy.</summary>
    Victory = 3,

    /// <summary>An outfit sold on its own (not bundled with a character); a player only needs one copy.</summary>
    Outfit = 4,

    /// <summary>A seated table animation (reaction played at the table between hands); a player only needs one copy.</summary>
    TableAnimation = 5
}

/// <summary>
/// A cosmetic or equipment item that belongs to a game and has a reference value in BRL cents.
/// </summary>
public sealed class GameItem
{
    /// <summary>
    /// Gets or sets the item identifier.
    /// </summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets the game this item belongs to.
    /// </summary>
    public Guid GameId { get; set; }

    /// <summary>
    /// Gets or sets the unique URL-friendly identifier.
    /// </summary>
    public string Slug { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the display name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional description.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets what kind of item this is.
    /// </summary>
    public GameItemKind Kind { get; set; } = GameItemKind.Cosmetic;

    /// <summary>
    /// Gets or sets the value of one chip at the table, in chip units (only for <see cref="GameItemKind.Chip"/>).
    /// </summary>
    public int? FaceValue { get; set; }

    /// <summary>
    /// Gets or sets the rarity label (e.g. Comum, Raro, Épico).
    /// </summary>
    public string Rarity { get; set; } = "Comum";

    /// <summary>
    /// Gets or sets the optional image URL.
    /// </summary>
    public string? ImageUrl { get; set; }

    /// <summary>
    /// Gets or sets the launch (store) price in BRL cents, set by the platform or studio.
    /// It is the item's quote until the first player-to-player sale.
    /// </summary>
    public int ReferencePriceCents { get; set; }

    /// <summary>
    /// Gets or sets the market quote in BRL cents: the median of recent player-to-player sales.
    /// <c>null</c> until the first sale. Every change is recorded in <see cref="GameItemPriceHistory"/>.
    /// </summary>
    public int? MarketPriceCents { get; set; }

    /// <summary>
    /// Gets or sets the store edition size. <c>null</c> means unlimited.
    /// </summary>
    public int? MaxSupply { get; set; }

    /// <summary>
    /// Gets or sets how many copies the store has sold (never above <see cref="MaxSupply"/>).
    /// </summary>
    public int StoreSoldCount { get; set; }

    /// <summary>
    /// Gets the current quote: the market price once players have traded, otherwise the launch price.
    /// </summary>
    public int CurrentPriceCents => MarketPriceCents ?? ReferencePriceCents;

    /// <summary>
    /// Gets or sets whether players can buy new copies from the store at the reference value.
    /// </summary>
    public bool IsSoldInStore { get; set; } = true;

    /// <summary>
    /// Gets or sets whether players can sell copies to each other.
    /// </summary>
    public bool IsTradable { get; set; } = true;

    /// <summary>
    /// Gets or sets the availability.
    /// </summary>
    public GameItemStatus Status { get; set; } = GameItemStatus.Active;

    /// <summary>
    /// Gets or sets the UTC creation time.
    /// </summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time of the last update.
    /// </summary>
    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>
/// One recorded reference value of an item. Appended on creation and on every value change.
/// </summary>
public sealed class GameItemPriceHistory
{
    /// <summary>
    /// Gets or sets the record identifier.
    /// </summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets the item.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the reference value from this moment on, in BRL cents.
    /// </summary>
    public int PriceCents { get; set; }

    /// <summary>
    /// Gets or sets why the value changed (e.g. <c>Initial</c>, <c>AdminUpdate</c>).
    /// </summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets who changed it, when a person did.
    /// </summary>
    public Guid? ChangedByUserId { get; set; }

    /// <summary>
    /// Gets or sets when the value took effect, in UTC.
    /// </summary>
    public DateTime RecordedAtUtc { get; set; }
}

/// <summary>
/// Whether an inventory copy is free to use or reserved by a market listing.
/// </summary>
public enum InventoryItemStatus
{
    /// <summary>The player holds the item.</summary>
    Owned = 0,

    /// <summary>The item is announced on the market and cannot be listed again or moved.</summary>
    Listed = 1,

    /// <summary>The chip was brought to a chip table and cannot be listed or moved until the player leaves.</summary>
    InPlay = 2
}

/// <summary>
/// One copy of an item owned by a player. Copies are individual rows so they can change owners safely.
/// </summary>
public sealed class UserInventoryItem
{
    /// <summary>
    /// Gets or sets the copy identifier.
    /// </summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets the current owner.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the catalog item.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets whether the copy is free or listed.
    /// </summary>
    public InventoryItemStatus Status { get; set; } = InventoryItemStatus.Owned;

    /// <summary>
    /// Gets or sets the chip table session holding this copy while it is <see cref="InventoryItemStatus.InPlay"/>.
    /// </summary>
    public Guid? ChipSessionId { get; set; }

    /// <summary>
    /// Gets or sets how the current owner got it (e.g. <c>StorePurchase</c>, <c>MarketPurchase</c>, <c>Grant</c>).
    /// </summary>
    public string AcquisitionType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets what the current owner paid, in cents.
    /// </summary>
    public int AcquiredPriceCents { get; set; }

    /// <summary>
    /// Gets or sets when the current owner got it, in UTC.
    /// </summary>
    public DateTime AcquiredAtUtc { get; set; }
}

/// <summary>
/// State of a player-to-player sale offer.
/// </summary>
public enum MarketListingStatus
{
    /// <summary>Waiting for a buyer.</summary>
    Active = 0,

    /// <summary>Bought; the item changed owners.</summary>
    Sold = 1,

    /// <summary>Withdrawn by the seller.</summary>
    Cancelled = 2
}

/// <summary>
/// A player's offer to sell one inventory copy to other players.
/// </summary>
public sealed class MarketListing
{
    /// <summary>
    /// Gets or sets the listing identifier.
    /// </summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets the inventory copy being sold.
    /// </summary>
    public Guid InventoryItemId { get; set; }

    /// <summary>
    /// Gets or sets the catalog item (denormalized for searching).
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the seller.
    /// </summary>
    public Guid SellerUserId { get; set; }

    /// <summary>
    /// Gets or sets the asking price paid by the buyer, in cents.
    /// </summary>
    public int PriceCents { get; set; }

    /// <summary>
    /// Gets or sets the platform fee withheld on sale, in cents.
    /// </summary>
    public int? FeeCents { get; set; }

    /// <summary>
    /// Gets or sets the listing state.
    /// </summary>
    public MarketListingStatus Status { get; set; } = MarketListingStatus.Active;

    /// <summary>
    /// Gets or sets the buyer, once sold.
    /// </summary>
    public Guid? BuyerUserId { get; set; }

    /// <summary>
    /// Gets or sets the UTC creation time.
    /// </summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was sold, in UTC.
    /// </summary>
    public DateTime? SoldAtUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was cancelled, in UTC.
    /// </summary>
    public DateTime? CancelledAtUtc { get; set; }
}
