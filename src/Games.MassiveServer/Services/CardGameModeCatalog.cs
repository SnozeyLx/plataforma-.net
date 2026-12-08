namespace Games.MassiveServer.Services;

/// <summary>Describes the authoritative ruleset and lobby capacity for a supported table card game mode.</summary>
public sealed record CardGameModeSpec(
    string Code,
    string DisplayName,
    int GameKind,
    int MaxSeats,
    int MinPlayersToStart,
    int CenterBoardSlotCount,
    long DefaultBuyIn,
    long SmallBlind,
    long BigBlind,
    bool AllowsSoloWithHouse);

/// <summary>Central registry of supported table card game modes.</summary>
public static class CardGameModeCatalog
{
    public static CardGameModeSpec Poker { get; } = new(
        Code: "poker",
        DisplayName: "Texas Hold'em",
        GameKind: 0,
        MaxSeats: 9,
        MinPlayersToStart: 2,
        CenterBoardSlotCount: 5,
        DefaultBuyIn: 300,
        SmallBlind: 10,
        BigBlind: 20,
        AllowsSoloWithHouse: false);

    public static CardGameModeSpec Omaha { get; } = new(
        Code: "omaha",
        DisplayName: "Omaha (4 Cartas)",
        GameKind: 1,
        MaxSeats: 9,
        MinPlayersToStart: 2,
        CenterBoardSlotCount: 5,
        DefaultBuyIn: 300,
        SmallBlind: 10,
        BigBlind: 20,
        AllowsSoloWithHouse: false);

    public static CardGameModeSpec ShortDeck { get; } = new(
        Code: "short-deck",
        DisplayName: "Short Deck (6+)",
        GameKind: 2,
        MaxSeats: 9,
        MinPlayersToStart: 2,
        CenterBoardSlotCount: 5,
        DefaultBuyIn: 300,
        SmallBlind: 10,
        BigBlind: 20,
        AllowsSoloWithHouse: false);

    public static CardGameModeSpec Blackjack { get; } = new(
        Code: "blackjack",
        DisplayName: "Blackjack (21)",
        GameKind: 3,
        MaxSeats: 7,
        MinPlayersToStart: 1,
        CenterBoardSlotCount: 5,
        DefaultBuyIn: 300,
        SmallBlind: 10,
        BigBlind: 20,
        AllowsSoloWithHouse: true);

    public static CardGameModeSpec Truco { get; } = new(
        Code: "truco",
        DisplayName: "Truco Paulista",
        GameKind: 4,
        MaxSeats: 4,
        MinPlayersToStart: 2,
        CenterBoardSlotCount: 1,
        DefaultBuyIn: 300,
        SmallBlind: 10,
        BigBlind: 20,
        AllowsSoloWithHouse: false);

    /// <summary>Poker Party's colour-matching shedding game: 7 cards each, first to empty the hand takes the pot.</summary>
    public static CardGameModeSpec Ultima { get; } = new(
        Code: "ultima",
        DisplayName: "ÚLTIMA!",
        GameKind: 5,
        MaxSeats: UltimaTableEngine.MaxSeats,
        MinPlayersToStart: 2,
        CenterBoardSlotCount: 1,
        DefaultBuyIn: UltimaTableEngine.DefaultStake * 15,
        SmallBlind: UltimaTableEngine.DefaultStake,
        BigBlind: UltimaTableEngine.DefaultStake,
        AllowsSoloWithHouse: false);

    /// <summary>Buraco (1x1 or 2x2): two decks, melds and canastras; the team with more points takes the pot.</summary>
    public static CardGameModeSpec Buraco { get; } = new(
        Code: "buraco",
        DisplayName: "Buraco",
        GameKind: 6,
        MaxSeats: BuracoTableEngine.MaxSeats,
        MinPlayersToStart: 2,
        CenterBoardSlotCount: 1,
        DefaultBuyIn: BuracoTableEngine.DefaultStake * 15,
        SmallBlind: BuracoTableEngine.DefaultStake,
        BigBlind: BuracoTableEngine.DefaultStake,
        AllowsSoloWithHouse: false);

    public static IReadOnlyList<CardGameModeSpec> All { get; } =
    [
        Poker,
        Omaha,
        ShortDeck,
        Blackjack,
        Truco,
        Ultima,
        Buraco
    ];

    public static bool TryNormalize(string? gameMode, out CardGameModeSpec spec)
    {
        var normalized = gameMode?.Trim();
        if (!string.IsNullOrEmpty(normalized))
        {
            foreach (var candidate in All)
            {
                if (string.Equals(candidate.Code, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    spec = candidate;
                    return true;
                }
            }
        }

        spec = Poker;
        return false;
    }

    public static bool IsSupported(string? gameMode) => TryNormalize(gameMode, out _);
}
