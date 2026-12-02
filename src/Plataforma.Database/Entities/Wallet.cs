namespace Plataforma.Database.Entities;

/// <summary>
/// A player's platform balance in BRL cents.
/// </summary>
/// <remarks>
/// The balance only changes together with a <see cref="WalletTransaction"/> row, inside one database transaction.
/// Never update it directly: use the wallet ledger service, which also enforces that it never goes negative.
/// </remarks>
public sealed class Wallet
{
    /// <summary>
    /// Gets or sets the owner. One wallet per player.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the available balance in BRL cents.
    /// </summary>
    public long BalanceCents { get; set; }

    /// <summary>
    /// Gets or sets the UTC creation time.
    /// </summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time of the last balance change.
    /// </summary>
    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>
/// Why a wallet balance changed.
/// </summary>
public enum WalletTransactionType
{
    /// <summary>Pix top-up confirmed by the payment provider.</summary>
    Deposit = 0,

    /// <summary>Balance reserved for a withdrawal request.</summary>
    Withdrawal = 1,

    /// <summary>A withdrawal was rejected or failed and its amount returned.</summary>
    WithdrawalReversal = 2,

    /// <summary>A game bought from the store.</summary>
    GamePurchase = 3,

    /// <summary>An item bought from the store at its reference value.</summary>
    ItemPurchase = 4,

    /// <summary>An item bought from another player.</summary>
    MarketPurchase = 5,

    /// <summary>Net proceeds of an item sold to another player (after the platform fee).</summary>
    MarketSale = 6,

    /// <summary>A Pix top-up was refunded to the payer.</summary>
    DepositRefund = 7,

    /// <summary>Manual correction by an administrator.</summary>
    Adjustment = 8
}

/// <summary>
/// An immutable line of a player's wallet statement.
/// </summary>
public sealed class WalletTransaction
{
    /// <summary>
    /// Gets or sets the transaction identifier.
    /// </summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets the wallet owner.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the kind of movement.
    /// </summary>
    public WalletTransactionType Type { get; set; }

    /// <summary>
    /// Gets or sets the signed amount in cents: positive credits, negative debits.
    /// </summary>
    public long AmountCents { get; set; }

    /// <summary>
    /// Gets or sets the balance right after this movement, in cents.
    /// </summary>
    public long BalanceAfterCents { get; set; }

    /// <summary>
    /// Gets or sets the platform fee withheld from this movement, in cents (market sales).
    /// </summary>
    public long FeeCents { get; set; }

    /// <summary>
    /// Gets or sets the text shown in the statement.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets what the movement refers to (e.g. <c>Deposit</c>, <c>MarketListing</c>, <c>Game</c>).
    /// </summary>
    public string? ReferenceType { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the referenced record.
    /// </summary>
    public Guid? ReferenceId { get; set; }

    /// <summary>
    /// Gets or sets a unique key that prevents the same business event from moving money twice.
    /// </summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the UTC creation time.
    /// </summary>
    public DateTime CreatedAtUtc { get; set; }
}
