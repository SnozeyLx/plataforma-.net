using Plataforma.Database.Entities;

namespace Plataforma.AuthApi.Contracts;

/// <summary>Wallet overview shown on the wallet page.</summary>
public sealed record WalletSummaryResponse(
    long BalanceCents,
    long InventoryValueCents,
    int InventoryItemCount,
    long PendingWithdrawalCents,
    WalletLimitsResponse Limits);

/// <summary>Rules the wallet page needs to validate input before calling the API.</summary>
public sealed record WalletLimitsResponse(
    bool PixAvailable,
    int MinDepositCents,
    int MaxDepositCents,
    bool WithdrawalsEnabled,
    bool WithdrawalsRequireApproval,
    string PayoutMode,
    int MinWithdrawalCents,
    int MaxWithdrawalCents,
    int DailyWithdrawalLimitCents,
    int MarketFeePercent,
    int ListingMinPercentOfReference,
    int ListingMaxPercentOfReference,
    bool WithdrawalsRequireTwoFactor);

/// <summary>One statement line.</summary>
public sealed record WalletTransactionResponse(
    Guid TransactionId,
    WalletTransactionType Type,
    long AmountCents,
    long BalanceAfterCents,
    long FeeCents,
    string Description,
    DateTimeOffset CreatedAtUtc);

/// <summary>Pix data the payer needs. Only returned while the charge awaits payment.</summary>
public sealed record PixChargeResponse(string BrCode, string? QrCodeImageUrl, string? PaymentLinkUrl);

/// <summary>A Pix top-up.</summary>
public sealed record WalletDepositResponse(
    Guid DepositId,
    WalletDepositStatus Status,
    int AmountCents,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? CompletedAtUtc,
    PixChargeResponse? Pix);

/// <summary>A withdrawal as shown to its owner (Pix key masked).</summary>
public sealed record WalletWithdrawalResponse(
    Guid WithdrawalId,
    WalletWithdrawalStatus Status,
    int AmountCents,
    string PixKeyMasked,
    string PixKeyType,
    string? FailureReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc);

/// <summary>A withdrawal as shown to administrators, with context for the fraud review.</summary>
public sealed record AdminWithdrawalResponse(
    Guid WithdrawalId,
    Guid UserId,
    string? PlayerName,
    string? Email,
    WalletWithdrawalStatus Status,
    int AmountCents,
    string PixKey,
    string PixKeyType,
    long CurrentBalanceCents,
    long DepositedLast30DaysCents,
    long MarketSalesLast30DaysCents,
    string? FailureReason,
    DateTimeOffset CreatedAtUtc);

/// <summary>Request body to top up the wallet.</summary>
public sealed record CreateDepositRequest(int AmountCents);

/// <summary>Request body to withdraw to a Pix key.</summary>
/// <summary>
/// Request body to withdraw. <c>TwoFactorCode</c>: current 6-digit authenticator code, required when
/// <c>Wallet:WithdrawalsRequireTwoFactor</c> is on (recovery codes are only for login).
/// </summary>
public sealed record CreateWithdrawalRequest(int AmountCents, string? PixKey, string? PixKeyType, string? TwoFactorCode = null);

/// <summary>Request body to approve a withdrawal. <c>EndToEndId</c>: Pix E2E id when paid by hand in the Woovi panel.</summary>
public sealed record ApproveWithdrawalRequest(string? EndToEndId);

/// <summary>Request body to reject a withdrawal.</summary>
public sealed record RejectWithdrawalRequest(string? Reason);
