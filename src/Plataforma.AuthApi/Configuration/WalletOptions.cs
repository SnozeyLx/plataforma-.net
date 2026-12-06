using Microsoft.Extensions.Options;

namespace Plataforma.AuthApi.Configuration;

/// <summary>
/// Business rules for wallet top-ups, withdrawals and the item market. All amounts are BRL cents.
/// </summary>
public sealed class WalletOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Wallet";

    /// <summary>Gets or sets the smallest top-up.</summary>
    public int MinDepositCents { get; set; } = 500;

    /// <summary>Gets or sets the largest top-up.</summary>
    public int MaxDepositCents { get; set; } = 100_000;

    /// <summary>Gets or sets whether players can request withdrawals.</summary>
    public bool WithdrawalsEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets whether an administrator must approve each withdrawal before the Pix is sent.
    /// Keep enabled until fraud monitoring exists: deposit + market + withdrawal is a laundering path.
    /// </summary>
    public bool WithdrawalsRequireApproval { get; set; } = true;

    /// <summary>
    /// Gets or sets whether a withdrawal needs the account's two-factor authentication on and a current
    /// authenticator code. A stolen password alone then cannot move money out of the wallet.
    /// </summary>
    public bool WithdrawalsRequireTwoFactor { get; set; } = true;

    /// <summary>Payout mode in which an administrator pays the Pix in the Woovi panel and marks it as paid.</summary>
    public const string ManualPayoutMode = "Manual";

    /// <summary>Payout mode in which approval asks the Woovi payments API to send the Pix at once.</summary>
    public const string WooviPayoutMode = "Woovi";

    /// <summary>
    /// Payout mode in which the payment is created at Woovi waiting for approval in the Woovi panel;
    /// approving or removing it there settles the withdrawal through webhooks.
    /// </summary>
    public const string WooviPanelPayoutMode = "WooviPanel";

    /// <summary>
    /// Gets or sets how approved withdrawals are paid: <c>Manual</c> (Pix sent by hand in the Woovi panel,
    /// then marked as paid), <c>WooviPanel</c> (payment created at Woovi, approved in the Woovi panel) or
    /// <c>Woovi</c> (sent at once through the Woovi payments API). Both Woovi modes need the payments feature enabled.
    /// </summary>
    public string PayoutMode { get; set; } = ManualPayoutMode;

    /// <summary>Gets whether approved withdrawals are paid by hand.</summary>
    public bool IsManualPayout => string.Equals(PayoutMode, ManualPayoutMode, StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets whether payouts wait for approval in the Woovi panel.</summary>
    public bool IsWooviPanelPayout => string.Equals(PayoutMode, WooviPanelPayoutMode, StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets the normalized payout mode name.</summary>
    public string NormalizedPayoutMode =>
        IsManualPayout ? ManualPayoutMode : IsWooviPanelPayout ? WooviPanelPayoutMode : WooviPayoutMode;

    /// <summary>Gets or sets the smallest withdrawal.</summary>
    public int MinWithdrawalCents { get; set; } = 1_000;

    /// <summary>Gets or sets the largest single withdrawal.</summary>
    public int MaxWithdrawalCents { get; set; } = 200_000;

    /// <summary>Gets or sets the most a player can withdraw per UTC day.</summary>
    public int DailyWithdrawalLimitCents { get; set; } = 200_000;

    /// <summary>Gets or sets the platform fee on player-to-player sales, in percent.</summary>
    public int MarketFeePercent { get; set; } = 15;

    /// <summary>Gets or sets the lowest listing price allowed, as a percentage of the item's reference value.</summary>
    public int ListingMinPercentOfReference { get; set; } = 50;

    /// <summary>Gets or sets the highest listing price allowed, as a percentage of the item's reference value.</summary>
    public int ListingMaxPercentOfReference { get; set; } = 300;

    /// <summary>Gets or sets how many recent sales form the market quote (median).</summary>
    public int MarketQuoteSampleSize { get; set; } = 10;

    /// <summary>Gets or sets how far back sales count for the market quote, in days.</summary>
    public int MarketQuoteWindowDays { get; set; } = 7;

    /// <summary>Gets or sets how many active listings a player can have at once.</summary>
    public int MaxActiveListingsPerUser { get; set; } = 20;
}

/// <summary>
/// Validates <see cref="WalletOptions"/> on startup.
/// </summary>
public sealed class WalletOptionsValidator : IValidateOptions<WalletOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, WalletOptions options)
    {
        var failures = new List<string>();

        if (options.MinDepositCents < 1 || options.MaxDepositCents < options.MinDepositCents)
        {
            failures.Add("Wallet deposit limits must satisfy 1 <= MinDepositCents <= MaxDepositCents.");
        }

        if (options.MinWithdrawalCents < 1
            || options.MaxWithdrawalCents < options.MinWithdrawalCents
            || options.DailyWithdrawalLimitCents < options.MinWithdrawalCents)
        {
            failures.Add("Wallet withdrawal limits must satisfy 1 <= MinWithdrawalCents <= MaxWithdrawalCents and DailyWithdrawalLimitCents >= MinWithdrawalCents.");
        }

        if (!options.IsManualPayout
            && !options.IsWooviPanelPayout
            && !string.Equals(options.PayoutMode, WalletOptions.WooviPayoutMode, StringComparison.OrdinalIgnoreCase))
        {
            failures.Add("Wallet:PayoutMode must be Manual, WooviPanel or Woovi.");
        }

        if (options.IsManualPayout && !options.WithdrawalsRequireApproval)
        {
            failures.Add("Wallet:PayoutMode=Manual requires WithdrawalsRequireApproval=true: someone has to pay each Pix by hand.");
        }

        if (options.MarketFeePercent is < 0 or > 100)
        {
            failures.Add("Wallet:MarketFeePercent must be between 0 and 100.");
        }

        if (options.ListingMinPercentOfReference < 1
            || options.ListingMaxPercentOfReference < options.ListingMinPercentOfReference)
        {
            failures.Add("Wallet listing bounds must satisfy 1 <= ListingMinPercentOfReference <= ListingMaxPercentOfReference.");
        }

        if (options.MarketQuoteSampleSize < 1 || options.MarketQuoteWindowDays < 1)
        {
            failures.Add("Wallet:MarketQuoteSampleSize and MarketQuoteWindowDays must be at least 1.");
        }

        if (options.MaxActiveListingsPerUser < 1)
        {
            failures.Add("Wallet:MaxActiveListingsPerUser must be at least 1.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
