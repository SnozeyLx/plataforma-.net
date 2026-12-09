namespace Games.MassiveServer.Services;

/// <summary>
/// "Valor da rodada" chosen when a room is created: the big blind (poker modes), the base bet (Blackjack),
/// the ante per point (Truco) or the per-round stake (ÚLTIMA!, Buraco). The default buy-in scales with it.
/// </summary>
public static class TableStakes
{
    public const long Default = 20;
    public const long BuyInMultiplier = 15;

    public static readonly long[] Options = [10, 20, 50, 100, 200, 500];

    public static long Normalize(long stake) => Array.IndexOf(Options, stake) >= 0 ? stake : Default;

    public static long BuyInFor(long stake) => Normalize(stake) * BuyInMultiplier;
}
