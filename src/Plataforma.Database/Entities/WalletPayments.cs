namespace Plataforma.Database.Entities;

/// <summary>
/// Lifecycle of a Pix top-up.
/// </summary>
public enum WalletDepositStatus
{
    /// <summary>The Pix charge was created and awaits payment.</summary>
    Pending = 0,

    /// <summary>The payment was confirmed and the balance credited.</summary>
    Completed = 1,

    /// <summary>The charge expired unpaid.</summary>
    Expired = 2,

    /// <summary>The charge could not be created.</summary>
    Failed = 3,

    /// <summary>The payment was refunded and the balance debited back.</summary>
    Refunded = 4,

    /// <summary>A payment event did not match (amount, refund of spent balance) and needs a person.</summary>
    RequiresReview = 5
}

/// <summary>
/// A Pix top-up of a player's wallet.
/// </summary>
public sealed class WalletDeposit
{
    /// <summary>Gets or sets the deposit identifier, also sent to the provider as the correlation id.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the player.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets the requested amount in BRL cents.</summary>
    public int AmountCents { get; set; }

    /// <summary>Gets or sets the deposit state.</summary>
    public WalletDepositStatus Status { get; set; } = WalletDepositStatus.Pending;

    /// <summary>Gets or sets the payment provider name.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Gets or sets the correlation id sent to the provider. Unique.</summary>
    public string ProviderCorrelationId { get; set; } = string.Empty;

    /// <summary>Gets or sets the provider's charge id.</summary>
    public string? ProviderChargeId { get; set; }

    /// <summary>Gets or sets the Pix "copia e cola" payload.</summary>
    public string? PixBrCode { get; set; }

    /// <summary>Gets or sets the provider-hosted QR code image URL.</summary>
    public string? PixQrCodeImageUrl { get; set; }

    /// <summary>Gets or sets the provider-hosted payment page URL.</summary>
    public string? PaymentLinkUrl { get; set; }

    /// <summary>Gets or sets the provider transaction id of the confirmed payment.</summary>
    public string? ProviderTransactionId { get; set; }

    /// <summary>Gets or sets why the deposit needs review.</summary>
    public string? ReviewReason { get; set; }

    /// <summary>Gets or sets when the charge expires, in UTC.</summary>
    public DateTime? ExpiresAtUtc { get; set; }

    /// <summary>Gets or sets when the payment was confirmed, in UTC.</summary>
    public DateTime? CompletedAtUtc { get; set; }

    /// <summary>Gets or sets the UTC creation time.</summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Gets or sets the UTC time of the last update.</summary>
    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>
/// Lifecycle of a withdrawal to a Pix key.
/// </summary>
public enum WalletWithdrawalStatus
{
    /// <summary>Requested; the amount is already reserved (debited) and waits for an administrator.</summary>
    PendingApproval = 0,

    /// <summary>Sent to the provider; waiting for bank confirmation.</summary>
    Processing = 1,

    /// <summary>The bank confirmed the transfer.</summary>
    Completed = 2,

    /// <summary>The transfer failed and the amount was returned to the wallet.</summary>
    Failed = 3,

    /// <summary>An administrator rejected it and the amount was returned to the wallet.</summary>
    Rejected = 4,

    /// <summary>The outcome is unknown (e.g. provider timeout) and needs a person to reconcile.</summary>
    RequiresReview = 5
}

/// <summary>
/// A player's request to transfer wallet balance to a Pix key.
/// </summary>
public sealed class WalletWithdrawal
{
    /// <summary>Gets or sets the withdrawal identifier.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the player.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets the amount in BRL cents.</summary>
    public int AmountCents { get; set; }

    /// <summary>Gets or sets the destination Pix key.</summary>
    public string PixKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the key type: CPF, CNPJ, EMAIL, PHONE or RANDOM.</summary>
    public string PixKeyType { get; set; } = string.Empty;

    /// <summary>Gets or sets the withdrawal state.</summary>
    public WalletWithdrawalStatus Status { get; set; } = WalletWithdrawalStatus.PendingApproval;

    /// <summary>Gets or sets the payment provider name.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Gets or sets the correlation id sent to the provider. Unique.</summary>
    public string ProviderCorrelationId { get; set; } = string.Empty;

    /// <summary>Gets or sets the Pix end-to-end id of the confirmed transfer.</summary>
    public string? ProviderEndToEndId { get; set; }

    /// <summary>Gets or sets why it failed, was rejected or needs review.</summary>
    public string? FailureReason { get; set; }

    /// <summary>Gets or sets the administrator who approved or rejected it.</summary>
    public Guid? ReviewedByUserId { get; set; }

    /// <summary>Gets or sets when it was approved or rejected, in UTC.</summary>
    public DateTime? ReviewedAtUtc { get; set; }

    /// <summary>Gets or sets when Woovi accepted the payment request, in UTC. Null while in Processing means the
    /// request may never have reached Woovi (the process stopped between the status change and the call).</summary>
    public DateTime? PayoutRequestedAtUtc { get; set; }

    /// <summary>Gets or sets when the bank confirmed it, in UTC.</summary>
    public DateTime? CompletedAtUtc { get; set; }

    /// <summary>Gets or sets the UTC creation time.</summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Gets or sets the UTC time of the last update.</summary>
    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>
/// Records a processed payment provider webhook so retried deliveries are applied only once.
/// </summary>
/// <remarks>The raw payload is not stored: it contains the payer's name and tax identifier.</remarks>
public sealed class PaymentWebhookEvent
{
    /// <summary>Gets or sets the record identifier.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the payment provider name.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Gets or sets the provider event type.</summary>
    public string EventType { get; set; } = string.Empty;

    /// <summary>Gets or sets the unique key identifying the same event across retries.</summary>
    public string DeduplicationKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the deposit or withdrawal the event refers to, when found.</summary>
    public Guid? ReferenceId { get; set; }

    /// <summary>Gets or sets the provider environment reported by the event.</summary>
    public string? Environment { get; set; }

    /// <summary>Gets or sets what processing did.</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary>Gets or sets when the event was processed, in UTC.</summary>
    public DateTime ProcessedAtUtc { get; set; }
}
