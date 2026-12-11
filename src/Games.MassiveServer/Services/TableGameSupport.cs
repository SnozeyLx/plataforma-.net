using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Games.MassiveServer.Services;

/// <summary>Shared helpers for card table serialization, deck hashing, member wallets, and non-bot settlement tracking.</summary>
internal static class TableGameSupport
{
    public const byte CompressedMessageMarker = 1;
    /// <summary>Moedas de treino (mesas com bots): todo jogador entra com elas e volta a elas ao zerar.</summary>
    public const long PracticeCoins = 900;
    public const long DefaultStarterCoins = PracticeCoins;

    /// <summary>Treino: depois de zerar, o jogador tem esse tempo para sair antes de o servidor retirá-lo.</summary>
    public const float BustedLeaveSeconds = 5f;

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public static byte[] Serialize(PokerServerMessage message)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
        using var output = new MemoryStream();
        output.WriteByte(CompressedMessageMarker);
        using (var compressor = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            compressor.Write(json);
        }

        return output.ToArray();
    }

    public static byte[] CreateDirectStatus(string message) =>
        Serialize(new PokerServerMessage
        {
            Type = "status",
            Message = message
        });

    public static string NormalizeDisplayName(string? displayName, Guid userId)
    {
        var normalized = displayName?.Trim();
        return string.IsNullOrWhiteSpace(normalized)
            ? "Player-" + userId.ToString("N")[..6]
            : normalized[..Math.Min(normalized.Length, 32)];
    }

    /// <summary>Seat field "victory+emote+emote…" (victory animation plus the equipped table animations).</summary>
    public const int SeatAnimsMaxLength = 128;

    public static string SanitizeToken(string? value, string fallback, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return fallback;
        }

        return trimmed[..Math.Min(trimmed.Length, maxLength)];
    }

    public static string ComputeDeckHash(IReadOnlyList<PokerCard> deck, string salt)
    {
        var text = new StringBuilder(deck.Count * 4 + salt.Length + 4);
        for (var i = 0; i < deck.Count; i++)
        {
            if (i > 0)
            {
                text.Append(',');
            }

            text.Append(RankLabel(deck[i].Rank)).Append(SuitLabel(deck[i].Suit));
        }

        text.Append('|').Append(salt);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))
            .ToLowerInvariant();
    }

    public static void ShuffleWithCommitment(
        List<PokerCard> deck,
        out string serverSalt,
        out string commitmentHash)
    {
        for (var i = deck.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }

        for (var i = 0; i < deck.Count; i++)
        {
            var card = deck[i];
            deck[i] = new PokerCard
            {
                Suit = card.Suit,
                Rank = card.Rank,
                DeckIndex = i
            };
        }

        serverSalt = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        commitmentHash = ComputeDeckHash(deck, serverSalt);
    }

    public static string RankLabel(int rank) => rank switch
    {
        10 => "10",
        11 => "J",
        12 => "Q",
        13 => "K",
        14 => "A",
        _ => rank.ToString()
    };

    public static string SuitLabel(int suit) => suit switch
    {
        0 => "S",
        1 => "H",
        2 => "D",
        3 => "C",
        _ => "?"
    };

    public static string SuitSymbol(int suit) => suit switch
    {
        0 => "♠",
        1 => "♥",
        2 => "♦",
        3 => "♣",
        _ => "?"
    };

    public static long SafeAdd(long a, long b)
    {
        if (b <= 0)
        {
            return a;
        }

        return a > long.MaxValue - b ? long.MaxValue : a + b;
    }

    public static void RecordWalletSettlements(
        bool allowBots,
        IEnumerable<TableMemberState> members,
        Func<int, long> getSeatStack,
        Dictionary<Guid, long> pendingDeltas)
    {
        if (allowBots)
        {
            return;
        }

        foreach (var member in members)
        {
            if (member.IsSpectator)
            {
                continue;
            }

            var seatStack = member.SeatIndex >= 0 ? getSeatStack(member.SeatIndex) : 0;
            var currentTotal = SafeAdd(member.Wallet, seatStack);
            var delta = currentTotal - member.PersistedTotalCoins;
            if (delta == 0)
            {
                continue;
            }

            member.PersistedTotalCoins = currentTotal;
            pendingDeltas[member.UserId] = pendingDeltas.TryGetValue(member.UserId, out var existing)
                ? existing + delta
                : delta;
        }
    }

    public static IReadOnlyList<PokerWalletSettlement> DrainPendingWalletSettlements(
        bool allowBots,
        Dictionary<Guid, long> pendingDeltas)
    {
        if (allowBots || pendingDeltas.Count == 0)
        {
            pendingDeltas.Clear();
            return [];
        }

        var result = pendingDeltas
            .Where(pair => pair.Value != 0)
            .Select(pair => new PokerWalletSettlement(pair.Key, pair.Value))
            .ToArray();
        pendingDeltas.Clear();
        return result;
    }
}

/// <summary>Shared member connection &amp; wallet tracking across card table engines.</summary>
internal sealed class TableMemberState(
    Guid userId,
    string displayName,
    bool isSpectator,
    long startingCoins)
{
    public Guid UserId { get; } = userId;
    public string DisplayName { get; set; } = displayName;
    public bool IsSpectator { get; set; } = isSpectator;
    public bool IsConnected { get; set; }
    public bool ShowdownRevealOverride { get; set; }
    public int SeatIndex { get; set; } = -1;
    public int LastActionSequence { get; set; }
    public long Wallet { get; set; } = startingCoins;
    public long PersistedTotalCoins { get; set; } = startingCoins;
}

/// <summary>
/// Mesas de treino: os bots jogam uma rodada sozinhos; se a rodada seguinte também começaria sem humanos, eles saem.
/// </summary>
internal sealed class BotOnlyRounds
{
    private bool _playedAlone;

    /// <summary>Chamado ao começar cada rodada; true = remover os bots em vez de começar.</summary>
    public bool BotsMustLeave(bool noHumans)
    {
        if (!noHumans)
        {
            _playedAlone = false;
            return false;
        }

        if (_playedAlone)
        {
            _playedAlone = false;
            return true;
        }

        _playedAlone = true;
        return false;
    }
}
