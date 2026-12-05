namespace Plataforma.AuthApi.Services;

/// <summary>
/// Price rules shared by the store, the wallet and the item market.
/// </summary>
public static class StorePricing
{
    /// <summary>
    /// Gets the price charged for a game after its discount, in BRL cents. Never negative.
    /// </summary>
    /// <remarks>
    /// Integer arithmetic with half-up rounding. The portal's <c>getEffectivePriceCents</c> uses the same formula,
    /// so the price shown is exactly the amount debited.
    /// </remarks>
    public static int GetEffectivePriceCents(int priceCents, int discountPercent)
    {
        if (priceCents <= 0)
        {
            return 0;
        }

        var percent = Math.Clamp(discountPercent, 0, 100);
        return percent == 0 ? priceCents : (int)(((long)priceCents * (100 - percent) + 50) / 100);
    }

    /// <summary>
    /// Gets the discount in effect at <paramref name="nowUtc"/>: the configured percent inside its window
    /// (start inclusive, end exclusive; null bounds are open), otherwise zero.
    /// </summary>
    public static int GetActiveDiscountPercent(
        int discountPercent,
        DateTime? startsAtUtc,
        DateTime? endsAtUtc,
        DateTime nowUtc)
    {
        if (discountPercent <= 0
            || (startsAtUtc.HasValue && nowUtc < startsAtUtc.Value)
            || (endsAtUtc.HasValue && nowUtc >= endsAtUtc.Value))
        {
            return 0;
        }

        return Math.Clamp(discountPercent, 0, 100);
    }

    /// <summary>
    /// Gets the platform fee for a market sale, rounded half-up, in cents.
    /// </summary>
    public static int GetMarketFeeCents(int priceCents, int feePercent) =>
        (int)(((long)priceCents * Math.Clamp(feePercent, 0, 100) + 50) / 100);

    /// <summary>
    /// Formats cents as Brazilian reais for messages (e.g. <c>R$ 12,90</c>).
    /// </summary>
    public static string FormatBrl(long cents) =>
        (cents / 100m).ToString("C", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
}
