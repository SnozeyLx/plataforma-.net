using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Games.MassiveServer.Services;

public sealed class PokerClientCommand
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("seatIndex")]
    public int SeatIndex { get; set; } = -1;

    [JsonPropertyName("buyInAmount")]
    public long BuyInAmount { get; set; }

    [JsonPropertyName("handId")]
    public string HandId { get; set; } = string.Empty;

    [JsonPropertyName("sequenceNumber")]
    public int SequenceNumber { get; set; }

    [JsonPropertyName("actionType")]
    public int ActionType { get; set; }

    [JsonPropertyName("targetAmount")]
    public long TargetAmount { get; set; }

    [JsonPropertyName("reveal")]
    public bool Reveal { get; set; }

    /// <summary>"emote" command: the emote slot (e.g. "06_Taunt"); each client plays the seat's equipped clip.</summary>
    [JsonPropertyName("emote")]
    public string? Emote { get; set; }

    /// <summary>Buraco: indices of the hand cards a meld command uses.</summary>
    [JsonPropertyName("cards")]
    public int[]? Cards { get; set; }

    [JsonPropertyName("displayName")]
    public string? DisplayName { get; set; }

    [JsonPropertyName("avatarId")]
    public string? AvatarId { get; set; }

    [JsonPropertyName("victoryAnimId")]
    public string? VictoryAnimId { get; set; }

    /// <summary>Chip tables: the chips (face value and count) the player brings when sitting.</summary>
    [JsonPropertyName("chips")]
    public List<PokerChipCount>? Chips { get; set; }
}

/// <summary>Chips of one denomination in a sit command.</summary>
public sealed class PokerChipCount
{
    [JsonPropertyName("faceValue")]
    public int FaceValue { get; set; }

    [JsonPropertyName("count")]
    public int Count { get; set; }
}

/// <summary>Something the platform must persist for a chip table, in the order it happened.</summary>
public abstract record ChipTableEvent;

/// <summary>A hand finished: these are the stacks of every chip session at the table.</summary>
public sealed record ChipHandReportEvent(string HandKey, IReadOnlyList<(Guid SessionId, long StackUnits)> Stacks) : ChipTableEvent;

/// <summary>A chip player left the seat: pay the session's last reported stack back as chips.</summary>
public sealed record ChipCashOutEvent(Guid SessionId, Guid UserId, string Reason) : ChipTableEvent;

public sealed class PokerCommandResult(bool stateChanged, byte[]? directMessage = null)
{
    public bool StateChanged { get; } = stateChanged;
    public byte[]? DirectMessage { get; } = directMessage;
}

public sealed class PokerServerMessage
{
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    [JsonPropertyName("snapshot")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PokerRoomSnapshot? Snapshot { get; init; }

    [JsonPropertyName("privateHoleCards")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PokerCard[]? PrivateHoleCards { get; init; }

    [JsonPropertyName("replay")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PokerHandReplay? Replay { get; init; }

    [JsonPropertyName("message")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; init; }

    [JsonPropertyName("emote")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PokerEmoteEvent? Emote { get; init; }
}

/// <summary>Someone seated played an emote from the table's emote wheel.</summary>
public sealed record PokerEmoteEvent(
    [property: JsonPropertyName("seatIndex")] int SeatIndex,
    [property: JsonPropertyName("slot")] string Slot);

public sealed class PokerRoomSnapshot
{
    public string RoomId { get; init; } = string.Empty;
    public string GameCode { get; init; } = "poker";
    public string HandId { get; init; } = string.Empty;
    public int GameKind { get; init; }
    public int SecurityTier { get; init; }
    public int CurrencyKind { get; init; }
    public string CurrencyLabel { get; init; } = "moedas";
    /// <summary>Chip table: players sit with chip items from the inventory and bet only those chips.</summary>
    public bool IsChipTable { get; init; }
    public long ChipMinBuyIn { get; init; }
    public long ChipMaxBuyIn { get; init; }
    public bool ReplayEnabled { get; init; } = true;
    public bool AllowBots { get; init; }
    public bool IsPersistentWallet { get; init; } = true;
    public int MaxSeats { get; init; }
    public long SmallBlind { get; init; }
    public long BigBlind { get; init; }
    public long DefaultBuyIn { get; init; }
    public int CenterBoardSlotCount { get; init; } = 5;
    public long PotTotal { get; init; }
    public long CurrentHighestBet { get; init; }
    public long CallAmountNeeded { get; init; }
    public long MinRaiseToAmount { get; init; }
    public long MaxBetToAmount { get; init; }
    public bool CanCheck { get; init; }
    public bool LocalCanRaise { get; init; }
    public bool LocalCanToggleReveal { get; init; }
    public bool LocalCardsRevealed { get; init; }
    public bool LocalPlayerReady { get; init; }
    public bool LocalPlayerDisconnected { get; init; }
    public float LocalDisconnectGraceRemaining { get; init; }
    public float TurnSecondsRemaining { get; init; }
    public float TurnTimeLimit { get; init; } = 20f;
    public float ShowdownSecondsRemaining { get; init; }
    /// <summary>Seconds until the first deal at an idle table (0 = no countdown).</summary>
    public float StartCountdownSeconds { get; init; }
    public int ReadyPlayersCount { get; init; }
    public int TotalPlayersCount { get; init; }
    public int SpectatorCount { get; init; }
    public bool LocalPlayerSeated { get; init; }
    public int LocalSeatIndex { get; init; } = -1;
    public long LocalWalletBalance { get; init; }
    public int Street { get; init; }
    public int DealerSeat { get; init; } = -1;
    public int SmallBlindSeat { get; init; } = -1;
    public int BigBlindSeat { get; init; } = -1;
    public int TurnSeat { get; init; } = -1;
    public string DealerMessage { get; init; } = string.Empty;
    public string WinnerSummary { get; init; } = string.Empty;
    public string DeckCommitmentHash { get; init; } = string.Empty;
    public PokerSeatSnapshot[] Seats { get; init; } = [];
    public PokerRoundPlayerStat[] RoundStats { get; init; } = [];
    public PokerCard[] CommunityCards { get; init; } = [];
    public int[] DealtDeckIndices { get; init; } = [];

    /// <summary>Seat that placed each community card (-1 = dealer/board). Used by Truco to lay cards in front of players.</summary>
    public int[] CommunityCardSeats { get; init; } = [];

    /// <summary>Team match score (Truco tentos) and vazas won in the current hand.</summary>
    public int TeamAScore { get; init; }
    public int TeamBScore { get; init; }
    public int TeamATricks { get; init; }
    public int TeamBTricks { get; init; }
    public int ManilhaRank { get; init; }
    public int MatchTargetScore { get; init; }

    /// <summary>Unanimous vote that turns a bots-allowed table into a coin-backed one.</summary>
    public PokerRankedVoteSnapshot RankedVote { get; init; } = new();

    /// <summary>Set dressing chosen when the room was created (see <see cref="RoomSceneries"/>).</summary>
    public string Scenery { get; init; } = RoomSceneries.Default;

    /// <summary>ÚLTIMA!: coins each player puts in the pot per round (0 for other modes).</summary>
    public long RoundStake { get; init; }

    /// <summary>ÚLTIMA!: colour in play (0 vermelho, 1 amarelo, 2 verde, 3 azul; -1 none).</summary>
    public int ActiveColor { get; init; } = -1;

    /// <summary>ÚLTIMA!: 1 = clockwise, -1 = counter-clockwise.</summary>
    public int PlayDirection { get; init; } = 1;

    public int DrawPileCount { get; init; }

    /// <summary>ÚLTIMA!: the local player already drew this turn (may play the drawn card or pass).</summary>
    public bool LocalHasDrawn { get; init; }

    /// <summary>ÚLTIMA!: indices of the local hand that can be played right now.</summary>
    public int[] LocalPlayableCardIndices { get; init; } = [];

    public long[] StakeOptions { get; init; } = [];

    /// <summary>ÚLTIMA!: unanimous vote to change the per-round stake.</summary>
    public PokerStakeVoteSnapshot StakeVote { get; init; } = new();
    /// <summary>Buraco: the melds on the table (each team's piles), in the order they were laid down.</summary>
    public PokerMeldSnapshot[] Melds { get; init; } = [];
    /// <summary>Buraco: whether each team (A, B) already took its morto, and how many mortos are still untouched.</summary>
    public bool[] TeamTookMorto { get; init; } = [];
    public int MortosRemaining { get; init; }
}

/// <summary>Buraco: one meld (sequence of a suit) owned by a team; cards in sequence order.</summary>
public sealed class PokerMeldSnapshot
{
    public int Team { get; init; }
    public PokerCard[] Cards { get; init; } = [];
    /// <summary>7 or more cards.</summary>
    public bool IsCanastra { get; init; }
    /// <summary>No wild card (a canastra limpa when it is a canastra).</summary>
    public bool IsClean { get; init; }
}

public sealed class PokerStakeVoteSnapshot
{
    public bool Available { get; init; }
    public long ProposedStake { get; init; }
    public int Votes { get; init; }
    public int Needed { get; init; }
    public bool LocalVoted { get; init; }
    public string[] VoterPlayerIds { get; init; } = [];
}

public sealed class PokerSeatSnapshot
{
    public int SeatIndex { get; init; }
    public bool Occupied { get; init; }
    public bool IsBot { get; init; }
    public string PlayerId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string AvatarId { get; init; } = string.Empty;
    public string VictoryAnimId { get; init; } = string.Empty;
    public long Stack { get; init; }
    public long CurrentBet { get; init; }
    public long TotalHandContribution { get; init; }
    public bool IsDealer { get; init; }
    public bool IsSmallBlind { get; init; }
    public bool IsBigBlind { get; init; }
    public bool IsActiveTurn { get; init; }
    public bool HasFolded { get; init; }
    public bool IsAllIn { get; init; }
    public bool IsWinner { get; init; }
    public bool WaitingForNextHand { get; init; }
    public bool IsLocalPlayer { get; init; }
    public bool IsDisconnected { get; init; }
    public bool IsReadyForNextRound { get; init; }
    public float DisconnectGraceRemaining { get; init; }
    public float TurnSecondsRemaining { get; init; }
    public int HoleCardCount { get; init; }
    public string LastActionLabel { get; init; } = string.Empty;
    public PokerCard[] RevealedCards { get; init; } = [];
}

public sealed class PokerRoundPlayerStat
{
    public int SeatIndex { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public bool IsBot { get; init; }
    public bool HasFolded { get; init; }
    public bool IsLocalPlayer { get; init; }
    public bool IsWinner { get; init; }
    public bool IsReadyForNextRound { get; init; }
    public long TotalBet { get; init; }
    public long NetDelta { get; init; }
    public long FinalStack { get; init; }
    public string StatusLabel { get; init; } = string.Empty;
    public string HandDescription { get; init; } = string.Empty;
    public PokerCard[] RevealedCards { get; init; } = [];
}

public sealed class PokerCard
{
    public int Suit { get; init; }
    public int Rank { get; init; }
    public int DeckIndex { get; init; }
}

public sealed class PokerHandReplay
{
    public string HandId { get; init; } = string.Empty;
    public string DeckCommitmentHash { get; init; } = string.Empty;
    public string ServerSalt { get; init; } = string.Empty;
    public PokerCard[] FullDeckOrder { get; init; } = [];
    public PokerReplayAction[] Actions { get; init; } = [];
    public bool IsCommitmentVerified { get; init; }
}

public sealed class PokerReplayAction
{
    public int Sequence { get; init; }
    public int SeatIndex { get; init; }
    public string ActorName { get; init; } = string.Empty;
    public int Action { get; init; }
    public long Amount { get; init; }
}

public sealed class PokerTableEngine : ITableGameEngine
{
    private const int MaxSeats = 9;
    private const float TurnTimeLimitSeconds = 20f;
    private const float DisconnectGraceSeconds = 30f;
    private const float ShufflePhaseSeconds = 1.25f;
    private const float BotThinkSeconds = 0.85f;
    private const float AllInStreetDelaySeconds = 0.95f;
    private const float ShowdownSeconds = 30f;
    private const long StartingWallet = TableGameSupport.PracticeCoins;
    private const float BustedLeaveSeconds = TableGameSupport.BustedLeaveSeconds;

    private readonly Guid _matchId;
    private bool _allowBots;
    private readonly RankedTableSwitch _ranked = new();
    private readonly CardGameModeSpec _modeSpec;
    private readonly Player[] _seats = Enumerable.Range(0, MaxSeats)
        .Select(index => new Player(index))
        .ToArray();
    private readonly Dictionary<Guid, Member> _members = [];
    private readonly List<PokerCard> _deck = new(52);
    private readonly List<PokerCard> _communityCards = new(5);
    private readonly List<int> _dealtDeckIndices = new(52);
    private readonly List<PokerReplayAction> _actions = [];
    private readonly List<RoundStat> _lastRoundStats = [];
    private readonly Dictionary<Guid, long> _pendingWalletDeltas = [];
    private readonly List<ChipTableEvent> _chipEvents = [];
    private readonly bool _chipTable;
    private string _lastReportedChipHand = string.Empty;

    /// <summary>Smallest chip buy-in: 10 big blinds.</summary>
    public const long ChipMinBuyIn = 20;

    /// <summary>Largest chip buy-in: 100 big blinds.</summary>
    public const long ChipMaxBuyIn = 200;

    public bool IsPersistentWallet => !_allowBots && !_chipTable;

    public string Scenery { get; set; } = RoomSceneries.Default;

    /// <summary>Players bet chip items brought from the inventory (no bots, no coin wallet).</summary>
    public bool IsChipTable => _chipTable;

    /// <summary>Identifies this table's chip sessions at the platform.</summary>
    public string ChipTableKey => _matchId.ToString("N");

    private string CurrencyWord => _chipTable ? "fichas" : "moedas";

    /// <summary>Chip sessions seated right now (for heartbeats).</summary>
    public IReadOnlyList<Guid> ChipSessionIds =>
        _seats.Where(seat => seat.Occupied && seat.ChipSessionId is not null).Select(seat => seat.ChipSessionId!.Value).ToArray();

    /// <summary>Whether this player is already seated (or being seated) at the table.</summary>
    public bool IsSeated(Guid userId) => _members.TryGetValue(userId, out var member) && member.SeatIndex >= 0;

    /// <summary>Returns and clears the chip events produced since the last call, in order.</summary>
    public IReadOnlyList<ChipTableEvent> DrainChipEvents()
    {
        if (_chipEvents.Count == 0)
        {
            return [];
        }

        var events = _chipEvents.ToArray();
        _chipEvents.Clear();
        return events;
    }

    public bool AllowBots => _allowBots;

    public int SeatIndexOf(Guid userId) => _members.TryGetValue(userId, out var member) ? member.SeatIndex : -1;

    public int SeatedCount => _seats.Count(seat => seat.Occupied);

    public int SeatedHumanCount => _seats.Count(seat => seat.Occupied && !seat.IsBot);

    public bool RankedSwitchAwaitingBalances => _ranked.AwaitingBalances;

    public IReadOnlyList<Guid> WalletMemberIds =>
        _members.Values.Where(member => !member.IsSpectator).Select(member => member.UserId).ToArray();

    public void ProvideRankedBalances(IReadOnlyDictionary<Guid, long>? balances)
    {
        _ranked.ProvideBalances(balances);
        if (balances is null)
        {
            _dealerMessage = "Não foi possível confirmar os saldos. Votem novamente para valer moedas.";
        }
    }

    private Guid[] SeatedHumanIds() =>
        _members.Values
            .Where(member => member.SeatIndex >= 0 && !member.IsSpectator)
            .Select(member => member.UserId)
            .ToArray();

    private bool BotsSeated() => _seats.Any(seat => seat.Occupied && seat.IsBot);

    private PokerCommandResult ToggleRankedVote(Member member)
    {
        if (_chipTable)
        {
            return DirectStatus("Mesas de fichas já valem as fichas do inventário.");
        }

        var error = _ranked.ToggleVote(member.UserId, _allowBots, SeatedHumanIds(), BotsSeated());
        if (error is not null)
        {
            return DirectStatus(error);
        }

        if (_ranked.Requested)
        {
            _dealerMessage = "Todos votaram! A mesa passa a valer moedas ao fim da mão.";
        }

        return new PokerCommandResult(true);
    }

    /// <summary>Keeps the "no bots" vote in sync and, between hands, turns the table into a coin-backed one.</summary>
    private bool UpdateRankedSwitch()
    {
        if (!_allowBots)
        {
            return false;
        }

        if (!_ranked.Requested)
        {
            return _ranked.Sync(SeatedHumanIds(), BotsSeated());
        }

        if (!(_street is PokerStreet.WaitingForPlayers or PokerStreet.Showdown) || _ranked.Balances is not { } balances)
        {
            return false;
        }

        if (BotsSeated() || WalletMemberIds.Any(id => !balances.ContainsKey(id)))
        {
            _ranked.DiscardBalances();
            if (BotsSeated())
            {
                _ranked.ProvideBalances(null);
            }

            return false;
        }

        foreach (var member in _members.Values)
        {
            if (member.IsSpectator)
            {
                continue;
            }

            var persisted = Math.Max(0, balances[member.UserId]);
            if (member.SeatIndex >= 0)
            {
                var seat = _seats[member.SeatIndex];
                // Mesa valendo: o jogador fica com todas as moedas que tem na mesa.
                seat.Stack = persisted;
                seat.HandStartStack = persisted;
                member.Wallet = 0;
            }
            else
            {
                member.Wallet = persisted;
            }

            member.PersistedTotalCoins = persisted;
        }

        _pendingWalletDeltas.Clear();
        _allowBots = false;
        _ranked.Complete();
        _dealerMessage = "Mesa valendo moedas! Bots não são mais permitidos.";
        return true;
    }

    private int _handCounter;
    private int _botCounter;
    private int _actionSequence;
    private int _nextDeckIndex;
    private int _dealerSeat = -1;
    private int _previousDealerSeat = -1;
    private int _smallBlindSeat = -1;
    private int _bigBlindSeat = -1;
    private int _turnSeat = -1;
    private long _smallBlind = 10;
    private long _bigBlind = 20;
    private long _defaultBuyIn = 300;
    private long _potTotal;
    private long _highestBet;
    private long _minRaiseStep = 20;
    private float _phaseTimer;
    private float _turnSecondsRemaining;
    private float _showdownSecondsRemaining;
    private float _botThinkRemaining;
    private float _allInStreetDelayRemaining;
    private bool _allInRunoutPending;
    private bool _showdownWasUncontested;
    private string _handId = string.Empty;
    private string _serverSalt = string.Empty;
    private string _deckCommitmentHash = string.Empty;
    private string _dealerMessage = "Aguarde outro player entrar...";
    private readonly TableStartCountdown _startCountdown = new();
    private readonly BotOnlyRounds _botRounds = new();
    private string _winnerSummary = string.Empty;
    private PokerStreet _street = PokerStreet.WaitingForPlayers;

    /// <param name="roundStake">"Valor da rodada" = big blind (small blind is half; default buy-in scales with it).
    /// Ignored on chip tables, which always play 1/2.</param>
    public PokerTableEngine(Guid matchId, bool allowBots, string gameMode = "poker", bool chipTable = false, long roundStake = TableStakes.Default)
    {
        _matchId = matchId;
        _allowBots = allowBots && !chipTable;
        _chipTable = chipTable;
        _bigBlind = TableStakes.Normalize(roundStake);
        _smallBlind = Math.Max(1, _bigBlind / 2);
        _minRaiseStep = _bigBlind;
        _defaultBuyIn = TableStakes.BuyInFor(_bigBlind);
        if (chipTable)
        {
            // Chip tables: blinds 1/2 in chip units, buy-in between 10 and 100 big blinds.
            _smallBlind = 1;
            _bigBlind = 2;
            _minRaiseStep = 2;
            _defaultBuyIn = ChipMaxBuyIn;
            _dealerMessage = "Mesa de fichas: sente-se escolhendo as fichas que vai levar.";
        }

        if (!CardGameModeCatalog.TryNormalize(gameMode, out var spec)
            || (spec.Code != CardGameModeCatalog.Poker.Code
                && spec.Code != CardGameModeCatalog.Omaha.Code
                && spec.Code != CardGameModeCatalog.ShortDeck.Code))
        {
            throw new ArgumentOutOfRangeException(nameof(gameMode), gameMode, "Unsupported poker engine mode.");
        }

        _modeSpec = spec;
    }

    public void AddMember(Guid userId, string displayName, bool isSpectator, long startingCoins = StartingWallet)
    {
        var normalizedCoins = Math.Max(0, startingCoins);
        if (!_members.TryGetValue(userId, out var member))
        {
            member = new Member(userId, displayName, isSpectator, normalizedCoins);
            _members.Add(userId, member);
        }
        else if (member.SeatIndex < 0)
        {
            member.Wallet = normalizedCoins;
            member.PersistedTotalCoins = normalizedCoins;
        }

        member.DisplayName = NormalizeDisplayName(displayName, userId);
        member.IsSpectator = isSpectator;
        member.IsConnected = true;
        member.LastActionSequence = 0;

        if (member.SeatIndex >= 0)
        {
            var seat = _seats[member.SeatIndex];
            seat.IsDisconnected = false;
            seat.DisconnectGraceRemaining = 0;
            seat.LastActionLabel = "Reconectou";
        }
    }

    public void RemoveMember(Guid userId)
    {
        if (!_members.TryGetValue(userId, out var member))
        {
            return;
        }

        member.IsConnected = false;
        if (member.SeatIndex < 0)
        {
            return;
        }

        var seat = _seats[member.SeatIndex];
        seat.IsDisconnected = true;
        seat.DisconnectGraceRemaining = DisconnectGraceSeconds;
        seat.LastActionLabel = "Offline (30s)";

        if (IsBettingStreet() && _turnSeat == seat.SeatIndex && !seat.HasFolded && !seat.IsAllIn)
        {
            AutoTimeoutCheckOrFold(seat, "Desconectou na vez");
        }
    }

    public PokerCommandResult HandleCommand(Guid userId, PokerClientCommand command)
    {
        if (!_members.TryGetValue(userId, out var member) || !member.IsConnected)
        {
            return DirectStatus("Sua conexão não está mais associada a esta mesa.");
        }

        if (command.Type.Equals("snapshot", StringComparison.OrdinalIgnoreCase))
        {
            return new PokerCommandResult(false, CreateSnapshotMessage(userId));
        }

        if (member.IsSpectator)
        {
            return DirectStatus("Observadores não podem alterar a mesa.");
        }

        switch (command.Type.ToLowerInvariant())
        {
            case "sit":
                return Sit(member, command);
            case "stand":
                return Stand(member);
            case "action":
                return ApplyPlayerAction(member, command);
            case "addbot":
                return AddBot(command.BuyInAmount);
            case "removebot":
                return RemoveBot(command.SeatIndex);
            case "advanceshowdown":
                return AdvanceShowdown(member);
            case "replay":
                return RequestReplay(command.HandId);
            case "rankedvote":
                return ToggleRankedVote(member);
            case "toggle-reveal":
                return ToggleShowdownReveal(member, command.Reveal);
            case "disconnect":
                return DirectStatus("A simulação de desconexão não está disponível na mesa online.");
            default:
                return DirectStatus("Comando de poker desconhecido.");
        }
    }

    public byte[] CreateSnapshotMessage(Guid userId) => Serialize(CreateSnapshotEvent(userId));

    public static PokerClientCommand? ParseCommand(ReadOnlySpan<byte> payload) =>
        JsonSerializer.Deserialize<PokerClientCommand>(payload, JsonOptions);

    public bool Tick(float deltaSeconds)
    {
        if (deltaSeconds <= 0f)
        {
            return false;
        }

        var changed = UpdateRankedSwitch();
        foreach (var seat in _seats)
        {
            if (!seat.Occupied || seat.IsBot || !seat.IsDisconnected)
            {
                continue;
            }

            var previousSeconds = (int)Math.Ceiling(seat.DisconnectGraceRemaining);
            seat.DisconnectGraceRemaining = Math.Max(0, seat.DisconnectGraceRemaining - deltaSeconds);
            if (previousSeconds != (int)Math.Ceiling(seat.DisconnectGraceRemaining))
            {
                changed = true;
            }

            if (seat.DisconnectGraceRemaining <= 0)
            {
                if (IsBettingStreet() && seat.ParticipatedInCurrentHand)
                {
                    if (!seat.LeaveAfterHand)
                    {
                        LeaveSeatAfterCurrentHand(seat, "Desconectou");
                    }
                }
                else
                {
                    RemoveSeat(seat);
                }

                changed = true;
            }
        }

        if (_street == PokerStreet.WaitingForPlayers)
        {
            var playable = CountEligiblePlayersForNewHand() >= 2;
            return _startCountdown.Advance(playable, TableStartCountdown.RosterOf(_seats.Select(seat => seat.Occupied)),
                deltaSeconds, "Aguarde outro player entrar...", ref _dealerMessage, BeginHandIfReady) | changed;
        }

        if (_street == PokerStreet.ShufflingAndDealing)
        {
            _phaseTimer -= deltaSeconds;
            if (_phaseTimer <= 0)
            {
                StartPreflopAfterShuffle();
                return true;
            }

            return changed;
        }

        if (_allInRunoutPending)
        {
            _allInStreetDelayRemaining -= deltaSeconds;
            if (_allInStreetDelayRemaining <= 0)
            {
                StepAllInRunout();
                return true;
            }

            return changed;
        }

        if (_street == PokerStreet.Showdown)
        {
            var previousSeconds = (int)Math.Ceiling(_showdownSecondsRemaining);
            _showdownSecondsRemaining = Math.Max(0, _showdownSecondsRemaining - deltaSeconds);
            if (_showdownSecondsRemaining <= 0)
            {
                FinishShowdownAndPrepareNext();
                return true;
            }

            if (ShowdownSeconds - _showdownSecondsRemaining >= BustedLeaveSeconds && RemoveBustedPracticeHumans())
            {
                return true;
            }

            return changed || previousSeconds != (int)Math.Ceiling(_showdownSecondsRemaining);
        }

        if (IsBettingStreet() && _turnSeat >= 0)
        {
            var actingSeat = _seats[_turnSeat];
            if (actingSeat.IsBot)
            {
                // The turn clock also runs for bots: a stuck or failing decision must never stall the table.
                _turnSecondsRemaining = Math.Max(0f, _turnSecondsRemaining - deltaSeconds);
                if (_turnSecondsRemaining <= 0f)
                {
                    AutoTimeoutCheckOrFold(actingSeat, "Tempo esgotado");
                    return true;
                }

                _botThinkRemaining = Math.Max(0f, _botThinkRemaining - deltaSeconds);
                if (_botThinkRemaining <= 0f)
                {
                    try
                    {
                        ExecuteBotTurn(actingSeat);
                    }
                    catch (Exception)
                    {
                        AutoTimeoutCheckOrFold(actingSeat, "Tempo esgotado");
                    }

                    return true;
                }

                return changed;
            }

            var previousSeconds = (int)Math.Ceiling(_turnSecondsRemaining);
            _turnSecondsRemaining = Math.Max(0, _turnSecondsRemaining - deltaSeconds);
            if (_turnSecondsRemaining <= 0)
            {
                AutoTimeoutCheckOrFold(actingSeat, "Tempo esgotado");
                return true;
            }

            return changed || previousSeconds != (int)Math.Ceiling(_turnSecondsRemaining);
        }

        return changed;
    }

    private PokerCommandResult Sit(Member member, PokerClientCommand command)
    {
        if (_chipTable)
        {
            return DirectStatus("Nesta mesa você senta escolhendo as fichas do seu inventário.");
        }

        if (_ranked.Requested)
        {
            return DirectStatus("A mesa está passando a valer moedas. Sente-se quando a próxima mão começar.");
        }

        if (member.SeatIndex >= 0)
        {
            return DirectStatus("Você já está sentado à mesa.");
        }

        var seatIndex = command.SeatIndex;
        if (seatIndex < 0 || seatIndex >= MaxSeats || _seats[seatIndex].Occupied)
        {
            seatIndex = FindFirstEmptySeat();
        }

        if (seatIndex < 0)
        {
            return DirectStatus("Mesa cheia no momento.");
        }

        var seat = _seats[seatIndex];
        // Sempre senta com tudo: moedas de treino (mesa com bots) ou o saldo real (mesa valendo).
        var buyIn = member.Wallet;
        if (buyIn <= 0)
        {
            return DirectStatus("Saldo insuficiente para sentar à mesa.");
        }

        member.Wallet -= buyIn;
        TakeSeat(member, seat, buyIn, command.AvatarId, command.VictoryAnimId, null);
        return new PokerCommandResult(true);
    }

    /// <summary>
    /// Seats a chip player whose chips the platform already locked (session <paramref name="sessionId"/>).
    /// Returns false when no seat is free or the player is gone; the caller must then cash the session out.
    /// </summary>
    public bool SeatWithChips(Guid userId, int seatIndex, Guid sessionId, long units, string? avatarId, string? victoryAnimId)
    {
        if (!_chipTable || units <= 0 || !_members.TryGetValue(userId, out var member) || member.IsSpectator || !member.IsConnected || member.SeatIndex >= 0)
        {
            return false;
        }

        if (seatIndex < 0 || seatIndex >= MaxSeats || _seats[seatIndex].Occupied)
        {
            seatIndex = FindFirstEmptySeat();
        }

        if (seatIndex < 0)
        {
            return false;
        }

        TakeSeat(member, _seats[seatIndex], units, avatarId, victoryAnimId, sessionId);
        return true;
    }

    private void TakeSeat(Member member, Player seat, long stack, string? avatarId, string? victoryAnimId, Guid? chipSessionId)
    {
        var seatIndex = seat.SeatIndex;
        seat.Reset();
        seat.Occupied = true;
        seat.UserId = member.UserId;
        seat.DisplayName = member.DisplayName;
        seat.AvatarId = SanitizeToken(avatarId, "avatar_default", 48);
        seat.VictoryAnimId = SanitizeToken(victoryAnimId, "victory_cheers", TableGameSupport.SeatAnimsMaxLength);
        seat.Stack = stack;
        seat.ChipSessionId = chipSessionId;
        seat.WaitingForNextHand = _street != PokerStreet.WaitingForPlayers;
        seat.HasFolded = seat.WaitingForNextHand;
        seat.LastActionLabel = seat.WaitingForNextHand ? "Aguarda próx. rodada" : "Sentou";
        member.SeatIndex = seatIndex;

        // an idle table starts after the countdown (Tick)
    }

    private PokerCommandResult ToggleShowdownReveal(Member member, bool reveal)
    {
        if (_street != PokerStreet.Showdown
            || member.SeatIndex < 0
            || _seats[member.SeatIndex].WaitingForNextHand
            || (!_seats[member.SeatIndex].HasFolded && !_showdownWasUncontested))
        {
            return DirectStatus("Suas cartas não podem ser ocultadas nesta situação.");
        }

        member.ShowdownRevealOverride = reveal;
        return new PokerCommandResult(true);
    }

    private PokerCommandResult Stand(Member member)
    {
        if (member.SeatIndex < 0)
        {
            return DirectStatus("Você não está sentado à mesa.");
        }

        var seat = _seats[member.SeatIndex];
        if (IsBettingStreet() && seat.ParticipatedInCurrentHand)
        {
            if (seat.LeaveAfterHand)
            {
                return DirectStatus("Você sairá da mesa assim que esta mão terminar.");
            }

            LeaveSeatAfterCurrentHand(seat, "Saiu da mesa (Fold)");
            return new PokerCommandResult(true);
        }

        RemoveSeat(seat);
        return new PokerCommandResult(true);
    }

    /// <summary>
    /// Keeps a seat that already put chips in the pot until the hand ends so its contribution is never lost
    /// from the side-pot layers; it folds immediately when still able to act.
    /// </summary>
    private void LeaveSeatAfterCurrentHand(Player seat, string foldLabel)
    {
        seat.LeaveAfterHand = true;
        seat.IsReadyForNextRound = true;
        if (seat.HasFolded || seat.IsAllIn)
        {
            seat.LastActionLabel = "Sai ao fim da mão";
            return;
        }

        if (_turnSeat == seat.SeatIndex)
        {
            ApplyAction(seat, PokerAction.Fold, 0, foldLabel);
            return;
        }

        seat.HasFolded = true;
        seat.ActedThisStreet = true;
        seat.LastActionLabel = foldLabel;
        if (CountNonFoldedInHand() <= 1)
        {
            ResolveSingleSurvivorWin();
        }
        else if (IsBettingStreet() && _turnSeat >= 0 && IsBettingRoundComplete())
        {
            AdvanceTurnOrStreet();
        }
    }

    private PokerCommandResult AddBot(long requestedBuyIn)
    {
        if (!_allowBots)
        {
            return DirectStatus("Esta sala não permite bots.");
        }

        if (_ranked.Requested)
        {
            return DirectStatus("Todos votaram para valer moedas. Bots não podem entrar.");
        }

        var seatIndex = FindFirstEmptySeat();
        if (seatIndex < 0)
        {
            return DirectStatus("Não há assentos vazios para adicionar um bot.");
        }

        var seat = _seats[seatIndex];
        seat.Reset();
        seat.Occupied = true;
        seat.IsBot = true;
        seat.DisplayName = "Bot " + (++_botCounter);
        seat.PlayerId = "bot-" + _botCounter;
        seat.AvatarId = "bot_" + (_botCounter % 5);
        seat.VictoryAnimId = (_botCounter % 3) switch
        {
            0 => "victory_cheers",
            1 => "victory_fistpump",
            _ => "victory_dance"
        };
        seat.Stack = StartingWallet;
        seat.WaitingForNextHand = _street != PokerStreet.WaitingForPlayers;
        seat.HasFolded = seat.WaitingForNextHand;
        seat.IsReadyForNextRound = true;
        seat.LastActionLabel = seat.WaitingForNextHand ? "Aguarda próx. rodada" : "Entrou";

        return new PokerCommandResult(true);
    }

    private PokerCommandResult RemoveBot(int seatIndex)
    {
        if (seatIndex < 0 || seatIndex >= MaxSeats || !_seats[seatIndex].Occupied || !_seats[seatIndex].IsBot)
        {
            return DirectStatus("O assento selecionado não contém um bot.");
        }

        var seat = _seats[seatIndex];
        if (IsBettingStreet() && seat.ParticipatedInCurrentHand)
        {
            if (!seat.LeaveAfterHand)
            {
                LeaveSeatAfterCurrentHand(seat, "Bot removido (Fold)");
            }

            return new PokerCommandResult(true);
        }

        RemoveSeat(seat);
        return new PokerCommandResult(true);
    }

    private PokerCommandResult ApplyPlayerAction(Member member, PokerClientCommand command)
    {
        if (member.SeatIndex < 0 || !IsBettingStreet())
        {
            return DirectStatus("Você não pode agir agora.");
        }

        var seat = _seats[member.SeatIndex];
        if (_turnSeat != seat.SeatIndex || seat.IsDisconnected || seat.HasFolded || seat.IsAllIn)
        {
            return DirectStatus("Não é a sua vez de agir.");
        }

        if (!string.Equals(command.HandId, _handId, StringComparison.Ordinal)
            || command.SequenceNumber <= member.LastActionSequence)
        {
            return DirectStatus("A ação está desatualizada ou já foi processada.");
        }

        if (command.ActionType is < (int)PokerAction.Fold or > (int)PokerAction.AllIn)
        {
            return DirectStatus("Ação de poker inválida.");
        }

        var action = (PokerAction)command.ActionType;
        var toCall = Math.Max(0, _highestBet - seat.CurrentBet);
        var stackLimit = seat.CurrentBet + seat.Stack;

        // A raise to the whole stack is an all-in (also when it is smaller than a full min-raise),
        // and an all-in that cannot exceed the current bet is just a (possibly partial) call.
        if (action is PokerAction.Bet or PokerAction.Raise && command.TargetAmount >= stackLimit)
        {
            action = PokerAction.AllIn;
        }

        if (action == PokerAction.AllIn && stackLimit <= _highestBet)
        {
            action = toCall > 0 ? PokerAction.Call : PokerAction.Check;
        }

        if (action == PokerAction.Check && toCall > 0)
        {
            return DirectStatus("Não é possível passar: há uma aposta a pagar.");
        }

        if (action == PokerAction.Call && toCall == 0)
        {
            return DirectStatus("Não existe aposta para pagar; use passar.");
        }

        if (action is PokerAction.Bet or PokerAction.Raise or PokerAction.AllIn)
        {
            if (!seat.CanRaiseThisStreet || CountPlayersAbleToBet() <= 1)
            {
                return DirectStatus("Aumentar não é permitido nesta ação.");
            }

            var maxTotal = seat.CurrentBet + seat.Stack;
            var minimumTotal = _highestBet + _minRaiseStep;
            if (action != PokerAction.AllIn
                && (command.TargetAmount < minimumTotal || command.TargetAmount > maxTotal))
            {
                return DirectStatus("O valor do aumento está fora dos limites permitidos.");
            }

            if (action == PokerAction.AllIn && maxTotal <= seat.CurrentBet)
            {
                return DirectStatus("Você não tem fichas para apostar.");
            }
        }

        member.LastActionSequence = command.SequenceNumber;
        ApplyAction(seat, action, command.TargetAmount);
        return new PokerCommandResult(true);
    }

    private PokerCommandResult AdvanceShowdown(Member member)
    {
        if (_street != PokerStreet.Showdown)
        {
            return DirectStatus("A rodada ainda não chegou ao showdown.");
        }

        if (member.SeatIndex >= 0)
        {
            _seats[member.SeatIndex].IsReadyForNextRound = true;
            var roundStat = _lastRoundStats.FirstOrDefault(stat => stat.SeatIndex == member.SeatIndex);
            if (roundStat is not null)
            {
                roundStat.Ready = true;
            }
        }

        if (AreAllHumansReadyForNextRound())
        {
            FinishShowdownAndPrepareNext();
        }

        return new PokerCommandResult(true);
    }

    private PokerCommandResult RequestReplay(string requestedHandId)
    {
        var expectedDeckSize = _modeSpec.Code == CardGameModeCatalog.ShortDeck.Code ? 36 : 52;
        if (!string.Equals(requestedHandId, _handId, StringComparison.Ordinal)
            || _deck.Count != expectedDeckSize
            || _street != PokerStreet.Showdown)
        {
            return DirectStatus("Replay indisponível para esta rodada.");
        }

        var replay = new PokerHandReplay
        {
            HandId = _handId,
            DeckCommitmentHash = _deckCommitmentHash,
            ServerSalt = _serverSalt,
            FullDeckOrder = _deck.ToArray(),
            Actions = _actions.ToArray(),
            IsCommitmentVerified = string.Equals(
                ComputeDeckHash(_deck, _serverSalt),
                _deckCommitmentHash,
                StringComparison.Ordinal)
        };
        return new PokerCommandResult(false, Serialize(new PokerServerMessage
        {
            Type = "replay",
            Replay = replay
        }));
    }

    private void BeginHandIfReady()
    {
        if (_street != PokerStreet.WaitingForPlayers || CountEligiblePlayersForNewHand() < 2)
        {
            return;
        }

        if (_botRounds.BotsMustLeave(_allowBots && SeatedHumanCount == 0))
        {
            foreach (var bot in _seats.Where(seat => seat.Occupied && seat.IsBot).ToArray())
            {
                RemoveSeat(bot);
            }

            _dealerMessage = "Os bots saíram: a mesa ficou sem jogadores.";
            return;
        }

        _handCounter++;
        _handId = "hand-" + _handCounter.ToString("D4");
        _actionSequence = 0;
        _actions.Clear();
        _lastRoundStats.Clear();
        foreach (var member in _members.Values)
        {
            member.ShowdownRevealOverride = false;
        }
        _communityCards.Clear();
        _dealtDeckIndices.Clear();
        _potTotal = 0;
        _highestBet = 0;
        _minRaiseStep = _bigBlind;
        _winnerSummary = string.Empty;
        _turnSeat = -1;
        _turnSecondsRemaining = 0;
        _allInRunoutPending = false;
        _showdownWasUncontested = false;

        foreach (var seat in _seats)
        {
            if (!seat.Occupied)
            {
                continue;
            }

            var noFunds = seat.Stack <= 0;
            seat.WaitingForNextHand = noFunds;
            seat.ParticipatedInCurrentHand = !noFunds;
            seat.HasFolded = noFunds;
            seat.IsAllIn = false;
            seat.IsWinner = false;
            seat.CanRaiseThisStreet = !noFunds;
            seat.HandStartStack = seat.Stack;
            seat.CurrentBet = 0;
            seat.TotalHandContribution = 0;
            seat.ActedThisStreet = false;
            seat.IsReadyForNextRound = seat.IsBot;
            seat.FinalHandDescription = string.Empty;
            seat.LastActionLabel = noFunds ? "Sem saldo" : string.Empty;
            seat.HoleCards.Clear();
        }

        if (CountEligiblePlayersForNewHand() < 2)
        {
            _street = PokerStreet.WaitingForPlayers;
            _dealerMessage = "Aguarde outro player entrar...";
            return;
        }

        ShuffleDeckWithCommitment();
        _previousDealerSeat = _dealerSeat;
        AssignDealerAndBlinds();
        _street = PokerStreet.ShufflingAndDealing;
        _phaseTimer = ShufflePhaseSeconds;
        _dealerMessage = "Embaralhando as cartas...";
    }

    private void StartPreflopAfterShuffle()
    {
        // Players may stand up or time out during the shuffle animation.
        if (CountNonFoldedInHand() < 2)
        {
            AbortHandBeforeDeal();
            return;
        }

        if (!IsActiveHandSeat(_dealerSeat) || !IsActiveHandSeat(_smallBlindSeat) || !IsActiveHandSeat(_bigBlindSeat))
        {
            _dealerSeat = _previousDealerSeat;
            AssignDealerAndBlinds();
        }

        PostForcedBet(_seats[_smallBlindSeat], _smallBlind, "SB");
        PostForcedBet(_seats[_bigBlindSeat], _bigBlind, "BB");
        _highestBet = Math.Max(_seats[_smallBlindSeat].CurrentBet, _seats[_bigBlindSeat].CurrentBet);
        _minRaiseStep = _bigBlind;
        _nextDeckIndex = 0;

        var dealOrder = GetClockwiseActiveSeatsAfter(_dealerSeat);
        var holeCardCount = _modeSpec.Code == CardGameModeCatalog.Omaha.Code ? 4 : 2;
        for (var round = 0; round < holeCardCount; round++)
        {
            foreach (var seatIndex in dealOrder)
            {
                if (_nextDeckIndex >= _deck.Count)
                {
                    break;
                }

                var card = _deck[_nextDeckIndex++];
                _dealtDeckIndices.Add(card.DeckIndex);
                _seats[seatIndex].HoleCards.Add(card);
            }
        }

        _street = PokerStreet.Preflop;
        _turnSeat = dealOrder.Count == 2
            ? _smallBlindSeat
            : FindNextBettingSeatAfter(_bigBlindSeat);
        if (_turnSeat < 0)
        {
            StartAllInRunout();
        }
        else
        {
            PrepareTurn();
        }
    }

    private void ShuffleDeckWithCommitment()
    {
        _deck.Clear();
        var minRank = _modeSpec.Code == CardGameModeCatalog.ShortDeck.Code ? 6 : 2;
        for (var suit = 0; suit < 4; suit++)
        {
            for (var rank = minRank; rank <= 14; rank++)
            {
                _deck.Add(new PokerCard
                {
                    Suit = suit,
                    Rank = rank,
                    DeckIndex = _deck.Count
                });
            }
        }

        for (var i = _deck.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (_deck[i], _deck[j]) = (_deck[j], _deck[i]);
        }

        for (var i = 0; i < _deck.Count; i++)
        {
            var card = _deck[i];
            _deck[i] = new PokerCard
            {
                Suit = card.Suit,
                Rank = card.Rank,
                DeckIndex = i
            };
        }

        _serverSalt = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        _deckCommitmentHash = ComputeDeckHash(_deck, _serverSalt);
    }

    private bool IsActiveHandSeat(int seatIndex) =>
        seatIndex >= 0 && seatIndex < MaxSeats
        && _seats[seatIndex].Occupied
        && _seats[seatIndex].ParticipatedInCurrentHand
        && !_seats[seatIndex].HasFolded;

    private void AbortHandBeforeDeal()
    {
        foreach (var seat in _seats)
        {
            seat.ParticipatedInCurrentHand = false;
            seat.HasFolded = false;
            seat.WaitingForNextHand = false;
            seat.HoleCards.Clear();
        }

        _street = PokerStreet.WaitingForPlayers;
        _dealerSeat = _previousDealerSeat;
        _deck.Clear();
        _dealtDeckIndices.Clear();
        _handId = string.Empty;
        _deckCommitmentHash = string.Empty;
        _dealerMessage = "Aguarde outro player entrar..."; // the countdown restarts in Tick
    }

    private void AssignDealerAndBlinds()
    {
        _dealerSeat = FindNextEligibleSeatAfter(_dealerSeat);
        var active = GetClockwiseActiveSeatsAfter(_dealerSeat);
        if (active.Count == 2)
        {
            _smallBlindSeat = _dealerSeat;
            _bigBlindSeat = active[0];
        }
        else
        {
            _smallBlindSeat = active[0];
            _bigBlindSeat = active[1];
        }
    }

    private void PostForcedBet(Player seat, long amount, string label)
    {
        var paid = Math.Min(seat.Stack, amount);
        seat.Stack -= paid;
        seat.CurrentBet += paid;
        seat.TotalHandContribution += paid;
        _potTotal += paid;
        seat.IsAllIn = seat.Stack == 0;
        seat.LastActionLabel = label + " " + paid;
    }

    private void ApplyAction(Player seat, PokerAction action, long targetAmount, string? customLabel = null)
    {
        var toCall = Math.Max(0, _highestBet - seat.CurrentBet);
        long added = 0;
        switch (action)
        {
            case PokerAction.Fold:
                seat.HasFolded = true;
                seat.ActedThisStreet = true;
                seat.LastActionLabel = customLabel ?? "Fold";
                break;
            case PokerAction.Check:
                seat.ActedThisStreet = true;
                seat.LastActionLabel = customLabel ?? "Check";
                break;
            case PokerAction.Call:
                added = Math.Min(seat.Stack, toCall);
                CommitChips(seat, added);
                seat.ActedThisStreet = true;
                seat.LastActionLabel = customLabel ?? (seat.IsAllIn ? "All-In" : "Call " + added);
                break;
            case PokerAction.Bet:
            case PokerAction.Raise:
            case PokerAction.AllIn:
            {
                var previousHighest = _highestBet;
                var desiredTotal = action == PokerAction.AllIn
                    ? seat.CurrentBet + seat.Stack
                    : targetAmount;
                var finalTotal = Math.Min(desiredTotal, seat.CurrentBet + seat.Stack);
                added = Math.Max(0, finalTotal - seat.CurrentBet);
                CommitChips(seat, added);

                if (seat.CurrentBet > previousHighest)
                {
                    _highestBet = seat.CurrentBet;
                    var raiseSize = seat.CurrentBet - previousHighest;
                    if (raiseSize >= _minRaiseStep)
                    {
                        _minRaiseStep = Math.Max(_bigBlind, raiseSize);
                        ResetActedExcept(seat.SeatIndex);
                    }
                }

                seat.ActedThisStreet = true;
                seat.LastActionLabel = customLabel ?? (seat.IsAllIn ? "All-In " + seat.CurrentBet : "Raise " + seat.CurrentBet);
                break;
            }
        }

        seat.CanRaiseThisStreet = false;
        _actionSequence++;
        _actions.Add(new PokerReplayAction
        {
            Sequence = _actionSequence,
            SeatIndex = seat.SeatIndex,
            ActorName = seat.DisplayName,
            Action = (int)action,
            Amount = added
        });

        if (CountNonFoldedInHand() <= 1)
        {
            ResolveSingleSurvivorWin();
            return;
        }

        AdvanceTurnOrStreet();
    }

    private void CommitChips(Player seat, long amount)
    {
        var paid = Math.Min(seat.Stack, Math.Max(0, amount));
        seat.Stack -= paid;
        seat.CurrentBet += paid;
        seat.TotalHandContribution += paid;
        _potTotal += paid;
        seat.IsAllIn = seat.Stack == 0;
    }

    private void AdvanceTurnOrStreet()
    {
        var nextSeat = FindNextPendingBettingSeat(_turnSeat);
        if (nextSeat >= 0 && CountPlayersAbleToBet() > 0 && !IsBettingRoundComplete())
        {
            _turnSeat = nextSeat;
            PrepareTurn();
            return;
        }

        foreach (var seat in _seats)
        {
            seat.CurrentBet = 0;
            seat.ActedThisStreet = false;
            seat.CanRaiseThisStreet = seat.Occupied && seat.ParticipatedInCurrentHand && !seat.HasFolded && !seat.IsAllIn;
        }

        _highestBet = 0;
        _minRaiseStep = _bigBlind;
        if (_street == PokerStreet.River)
        {
            ResolveShowdown();
            return;
        }

        DealNextStreet();
        if (CountPlayersAbleToBet() <= 1)
        {
            StartAllInRunout();
            return;
        }

        _turnSeat = FindNextBettingSeatAfter(_dealerSeat);
        if (_turnSeat < 0)
        {
            StartAllInRunout();
            return;
        }

        PrepareTurn();
    }

    private void DealNextStreet()
    {
        var cardsToDeal = _street switch
        {
            PokerStreet.Preflop => 3,
            PokerStreet.Flop => 1,
            PokerStreet.Turn => 1,
            _ => 0
        };
        _street = _street switch
        {
            PokerStreet.Preflop => PokerStreet.Flop,
            PokerStreet.Flop => PokerStreet.Turn,
            PokerStreet.Turn => PokerStreet.River,
            _ => PokerStreet.Showdown
        };

        for (var i = 0; i < cardsToDeal; i++)
        {
            if (_nextDeckIndex >= _deck.Count)
            {
                break;
            }

            var card = _deck[_nextDeckIndex++];
            _dealtDeckIndices.Add(card.DeckIndex);
            _communityCards.Add(card);
        }
    }

    private void StartAllInRunout()
    {
        _turnSeat = -1;
        _turnSecondsRemaining = 0;
        _allInRunoutPending = true;
        _allInStreetDelayRemaining = AllInStreetDelaySeconds;
        _dealerMessage = "All-In! Abrindo as cartas restantes...";
    }

    private void StepAllInRunout()
    {
        if (_street == PokerStreet.River)
        {
            _allInRunoutPending = false;
            ResolveShowdown();
            return;
        }

        DealNextStreet();
        _allInStreetDelayRemaining = AllInStreetDelaySeconds;
        _dealerMessage = "All-In! " + _street + " na mesa...";
    }

    private void ResolveSingleSurvivorWin()
    {
        _turnSeat = -1;
        _turnSecondsRemaining = 0;
        _allInRunoutPending = false;
        _showdownWasUncontested = true;
        var winner = _seats.FirstOrDefault(seat =>
            seat.Occupied && seat.ParticipatedInCurrentHand && !seat.HasFolded);
        if (winner is not null)
        {
            winner.Stack += _potTotal;
            winner.IsWinner = true;
            winner.FinalHandDescription = "Vencedor (todos deram Fold)";
            _winnerSummary = winner.DisplayName + " levou " + _potTotal + " " + CurrencyWord + " (todos deram Fold)";
            _dealerMessage = _winnerSummary;
        }

        _street = PokerStreet.Showdown;
        _showdownSecondsRemaining = ShowdownSeconds;
        PrepareRoundStats();
        RecordWalletSettlements();
        RecordChipHandReport();
    }

    private void ResolveShowdown()
    {
        ReturnUncalledExcessContribution();
        _turnSeat = -1;
        _turnSecondsRemaining = 0;
        _allInRunoutPending = false;
        _showdownWasUncontested = false;
        _street = PokerStreet.Showdown;

        var contenders = _seats
            .Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand && !seat.HasFolded)
            .ToArray();
        var evaluations = contenders.ToDictionary(
            seat => seat.SeatIndex,
            seat => EvaluateBestHand(seat.HoleCards, _communityCards));
        var contributionCaps = _seats
            .Where(seat => seat.Occupied && seat.TotalHandContribution > 0)
            .Select(seat => seat.TotalHandContribution)
            .Distinct()
            .Order()
            .ToArray();
        var winnings = new Dictionary<int, long>();
        long previousCap = 0;

        foreach (var cap in contributionCaps)
        {
            var layerAmount = _seats
                .Where(seat => seat.Occupied && seat.TotalHandContribution > previousCap)
                .Sum(seat => Math.Min(seat.TotalHandContribution, cap) - previousCap);
            var eligible = contenders
                .Where(seat => seat.TotalHandContribution >= cap && evaluations.ContainsKey(seat.SeatIndex))
                .ToArray();
            if (eligible.Length == 0 && layerAmount > 0 && contenders.Length > 0)
            {
                // Dead money above every live contribution (e.g. a folded over-bettor) must still be awarded.
                var deepest = contenders.Max(seat => seat.TotalHandContribution);
                eligible = contenders.Where(seat => seat.TotalHandContribution == deepest).ToArray();
            }
            if (eligible.Length > 0 && layerAmount > 0)
            {
                var bestScore = eligible.Max(seat => evaluations[seat.SeatIndex].Score);
                var winners = eligible
                    .Where(seat => evaluations[seat.SeatIndex].Score == bestScore)
                    .OrderBy(seat => (seat.SeatIndex - _dealerSeat + MaxSeats) % MaxSeats)
                    .ToArray();
                var share = layerAmount / winners.Length;
                var remainder = layerAmount % winners.Length;
                for (var i = 0; i < winners.Length; i++)
                {
                    var index = winners[i].SeatIndex;
                    winnings[index] = winnings.GetValueOrDefault(index) + share + (i == 0 ? remainder : 0);
                }
            }

            previousCap = cap;
        }

        foreach (var seat in _seats.Where(seat => seat.ParticipatedInCurrentHand))
        {
            seat.FinalHandDescription = seat.HoleCards.Count >= 2
                ? EvaluateBestHand(seat.HoleCards, _communityCards).DisplayName
                : string.Empty;
        }

        foreach (var (seatIndex, amount) in winnings)
        {
            var seat = _seats[seatIndex];
            seat.Stack += amount;
            seat.IsWinner = true;
        }

        _winnerSummary = string.Join(
            " | ",
            winnings.OrderBy(pair => pair.Key).Select(pair =>
            {
                var seat = _seats[pair.Key];
                return seat.DisplayName + " +" + pair.Value + " " + CurrencyWord + " (" + seat.FinalHandDescription + ")";
            }));
        if (string.IsNullOrEmpty(_winnerSummary))
        {
            _winnerSummary = "Showdown concluído";
        }

        _dealerMessage = _winnerSummary;
        _showdownSecondsRemaining = ShowdownSeconds;
        PrepareRoundStats();
        RecordWalletSettlements();
        RecordChipHandReport();
    }

    private void PrepareRoundStats()
    {
        _lastRoundStats.Clear();
        foreach (var seat in _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand))
        {
            _lastRoundStats.Add(new RoundStat
            {
                SeatIndex = seat.SeatIndex,
                DisplayName = seat.DisplayName,
                IsBot = seat.IsBot,
                HasFolded = seat.HasFolded,
                IsWinner = seat.IsWinner,
                TotalBet = seat.TotalHandContribution,
                NetDelta = seat.Stack - seat.HandStartStack,
                FinalStack = seat.Stack,
                StatusLabel = seat.HasFolded ? "Fold" : seat.IsWinner ? "Vencedor" : "Showdown",
                HandDescription = seat.FinalHandDescription,
                Cards = _showdownWasUncontested ? [] : seat.HoleCards.ToArray(),
                Ready = seat.IsBot
            });
        }
    }

    private void ReturnUncalledExcessContribution()
    {
        var contributors = _seats
            .Where(seat => seat.Occupied && seat.TotalHandContribution > 0)
            .OrderByDescending(seat => seat.TotalHandContribution)
            .ToArray();
        if (contributors.Length < 2 || contributors[0].TotalHandContribution == contributors[1].TotalHandContribution)
        {
            return;
        }

        var refund = contributors[0].TotalHandContribution - contributors[1].TotalHandContribution;
        contributors[0].Stack += refund;
        contributors[0].TotalHandContribution -= refund;
        contributors[0].CurrentBet = Math.Max(0, contributors[0].CurrentBet - refund);
        _potTotal = Math.Max(0, _potTotal - refund);
    }

    private void FinishShowdownAndPrepareNext()
    {
        foreach (var seat in _seats.ToArray())
        {
            if (!seat.Occupied)
            {
                continue;
            }

            if (seat.Stack <= 0 || seat.LeaveAfterHand)
            {
                RemoveSeat(seat);
                continue;
            }

            seat.WaitingForNextHand = false;
            seat.IsReadyForNextRound = false;
            seat.HasFolded = false;
        }

        _street = PokerStreet.WaitingForPlayers;
        _dealerMessage = "Aguarde a próxima rodada...";
        _turnSeat = -1;
        _communityCards.Clear();
        _dealtDeckIndices.Clear();
        _deck.Clear();
        _handId = string.Empty;
        _deckCommitmentHash = string.Empty;
        _winnerSummary = string.Empty;
        _potTotal = 0;
        _highestBet = 0;
        _turnSecondsRemaining = 0;
        _showdownSecondsRemaining = 0;
        BeginHandIfReady();
    }

    private void AutoTimeoutCheckOrFold(Player seat, string reason)
    {
        var toCall = Math.Max(0, _highestBet - seat.CurrentBet);
        ApplyAction(seat, toCall == 0 ? PokerAction.Check : PokerAction.Fold, 0, reason);
    }

    private void ExecuteBotTurn(Player bot)
    {
        var toCall = Math.Max(0, _highestBet - bot.CurrentBet);
        if (toCall == 0)
        {
            ApplyAction(bot, PokerAction.Check, 0, "Bot Check");
            return;
        }

        var strength = EstimateBotStrength(bot);
        var potOdds = toCall / Math.Max(1d, (double)_potTotal + toCall);
        if (strength < 0.25 && potOdds >= 0.2)
        {
            ApplyAction(bot, PokerAction.Fold, 0, "Bot Fold");
            return;
        }

        var raiseTo = _highestBet + _minRaiseStep;
        if (strength >= 0.82
            && bot.CanRaiseThisStreet
            && CountPlayersAbleToBet() > 1
            && raiseTo <= bot.CurrentBet + bot.Stack
            && RandomNumberGenerator.GetInt32(100) < 20)
        {
            ApplyAction(bot, PokerAction.Raise, raiseTo, "Bot Raise");
        }
        else if (toCall >= bot.Stack && strength < 0.7)
        {
            ApplyAction(bot, PokerAction.Fold, 0, "Bot Fold");
        }
        else
        {
            ApplyAction(bot, PokerAction.Call, 0, "Bot Call " + Math.Min(bot.Stack, toCall));
        }
    }

    private double EstimateBotStrength(Player bot)
    {
        if (_communityCards.Count == 0 && bot.HoleCards.Count >= 2)
        {
            var bestPairStrength = 0.05;
            for (var i = 0; i < bot.HoleCards.Count - 1; i++)
            {
                for (var j = i + 1; j < bot.HoleCards.Count; j++)
                {
                    var first = bot.HoleCards[i];
                    var second = bot.HoleCards[j];
                    var strength = ((first.Rank + second.Rank) / 28d) * 0.6;
                    if (first.Rank == second.Rank)
                    {
                        strength += 0.32;
                    }

                    if (first.Suit == second.Suit)
                    {
                        strength += 0.08;
                    }

                    bestPairStrength = Math.Max(bestPairStrength, strength);
                }
            }

            return Math.Clamp(bestPairStrength, 0.05, 0.98);
        }

        var category = (int)(EvaluateBestHand(bot.HoleCards, _communityCards).Score >> 24);
        return category switch
        {
            0 => 0.22,
            1 => 0.48,
            2 => 0.68,
            3 => 0.78,
            4 => 0.84,
            5 => 0.88,
            6 => 0.94,
            _ => 0.99
        };
    }

    private void PrepareTurn()
    {
        _turnSecondsRemaining = TurnTimeLimitSeconds;
        _botThinkRemaining = BotThinkSeconds;
        var seat = _turnSeat >= 0 ? _seats[_turnSeat] : null;
        _dealerMessage = seat is null
            ? string.Empty
            : seat.DisplayName + " é sua vez de agir.";
    }

    private bool AreAllHumansReadyForNextRound() =>
        _seats.Where(RequiresReadyConfirmation).All(seat => seat.IsReadyForNextRound);

    /// <summary>Only connected humans that will play the next hand need to press "Avançar".</summary>
    private static bool RequiresReadyConfirmation(Player seat) =>
        seat.Occupied && !seat.IsBot && !seat.IsDisconnected && !seat.LeaveAfterHand;

    private bool IsBettingRoundComplete() =>
        _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand && !seat.HasFolded && !seat.IsAllIn)
            .All(seat => seat.ActedThisStreet && seat.CurrentBet == _highestBet);

    private void ResetActedExcept(int actorSeat)
    {
        foreach (var seat in _seats)
        {
            if (seat.SeatIndex == actorSeat || !seat.Occupied || !seat.ParticipatedInCurrentHand
                || seat.HasFolded || seat.IsAllIn)
            {
                continue;
            }

            seat.ActedThisStreet = false;
            seat.CanRaiseThisStreet = true;
        }
    }

    private int FindNextPendingBettingSeat(int afterSeat)
    {
        for (var offset = 1; offset <= MaxSeats; offset++)
        {
            var index = (afterSeat + offset + MaxSeats) % MaxSeats;
            var seat = _seats[index];
            if (seat.Occupied && seat.ParticipatedInCurrentHand && !seat.HasFolded && !seat.IsAllIn
                && (!seat.ActedThisStreet || seat.CurrentBet < _highestBet))
            {
                return index;
            }
        }

        return -1;
    }

    private int FindNextBettingSeatAfter(int afterSeat)
    {
        for (var offset = 1; offset <= MaxSeats; offset++)
        {
            var index = (afterSeat + offset + MaxSeats) % MaxSeats;
            var seat = _seats[index];
            if (seat.Occupied && seat.ParticipatedInCurrentHand && !seat.HasFolded && !seat.IsAllIn)
            {
                return index;
            }
        }

        return -1;
    }

    private int FindNextEligibleSeatAfter(int afterSeat)
    {
        for (var offset = 1; offset <= MaxSeats; offset++)
        {
            var index = (afterSeat + offset + MaxSeats) % MaxSeats;
            var seat = _seats[index];
            if (seat.Occupied && seat.Stack > 0 && !seat.WaitingForNextHand)
            {
                return index;
            }
        }

        return -1;
    }

    private List<int> GetClockwiseActiveSeatsAfter(int afterSeat)
    {
        var active = new List<int>();
        for (var offset = 1; offset <= MaxSeats; offset++)
        {
            var index = (afterSeat + offset + MaxSeats) % MaxSeats;
            var seat = _seats[index];
            if (seat.Occupied && seat.ParticipatedInCurrentHand && !seat.HasFolded)
            {
                active.Add(index);
            }
        }

        return active;
    }

    private int FindFirstEmptySeat() => Array.FindIndex(_seats, seat => !seat.Occupied);

    private void RemoveSeat(Player seat)
    {
        if (_chipTable && seat.ChipSessionId is Guid sessionId && seat.UserId is Guid chipUserId)
        {
            // The stack is the one of the last reported hand (stacks only change inside hands).
            _chipEvents.Add(new ChipCashOutEvent(sessionId, chipUserId, seat.Stack <= 0 ? "Busted" : "Left"));
            if (_members.TryGetValue(chipUserId, out var chipMember))
            {
                chipMember.SeatIndex = -1;
            }
        }
        else if (seat.UserId is Guid userId && _members.TryGetValue(userId, out var member))
        {
            member.Wallet = member.Wallet > long.MaxValue - seat.Stack
                ? long.MaxValue
                : member.Wallet + seat.Stack;
            member.SeatIndex = -1;
            if (_allowBots && member.Wallet <= 0)
            {
                // Treino: quem zerou volta com as moedas de treino padrão.
                member.Wallet = StartingWallet;
            }
        }

        seat.Reset();
        if (CountNonFoldedInHand() <= 1 && IsBettingStreet())
        {
            ResolveSingleSurvivorWin();
        }

        RecordWalletSettlements();
    }

    /// <summary>Treino: humanos zerados que não saíram sozinhos são retirados da mesa.</summary>
    private bool RemoveBustedPracticeHumans()
    {
        if (!_allowBots)
        {
            return false;
        }

        var busted = _seats.Where(seat => seat.Occupied && !seat.IsBot && seat.Stack <= 0).ToArray();
        foreach (var seat in busted)
        {
            RemoveSeat(seat);
        }

        return busted.Length > 0;
    }

    public IReadOnlyList<PokerWalletSettlement> DrainPendingWalletSettlements()
    {
        if (_allowBots || _pendingWalletDeltas.Count == 0)
        {
            _pendingWalletDeltas.Clear();
            return [];
        }

        var result = _pendingWalletDeltas
            .Where(pair => pair.Value != 0)
            .Select(pair => new PokerWalletSettlement(pair.Key, pair.Value))
            .ToArray();
        _pendingWalletDeltas.Clear();
        return result;
    }

    /// <summary>Once per finished hand of a chip table: report every chip seat's stack (the pot is already paid).</summary>
    private void RecordChipHandReport()
    {
        if (!_chipTable || string.IsNullOrEmpty(_handId) || _handId == _lastReportedChipHand)
        {
            return;
        }

        var stacks = _seats
            .Where(seat => seat.Occupied && seat.ChipSessionId is not null)
            .Select(seat => (seat.ChipSessionId!.Value, Math.Max(0, seat.Stack)))
            .ToArray();
        _lastReportedChipHand = _handId;
        if (stacks.Length > 0)
        {
            _chipEvents.Add(new ChipHandReportEvent(_handId.Length <= 64 ? _handId : _handId[..64], stacks));
        }
    }

    private void RecordWalletSettlements()
    {
        if (_allowBots || _chipTable)
        {
            return;
        }

        foreach (var member in _members.Values)
        {
            if (member.IsSpectator)
            {
                continue;
            }

            var seatStack = member.SeatIndex >= 0 ? _seats[member.SeatIndex].Stack : 0;
            var currentTotal = member.Wallet > long.MaxValue - seatStack
                ? long.MaxValue
                : member.Wallet + seatStack;
            var delta = currentTotal - member.PersistedTotalCoins;
            if (delta == 0)
            {
                continue;
            }

            member.PersistedTotalCoins = currentTotal;
            _pendingWalletDeltas[member.UserId] = _pendingWalletDeltas.TryGetValue(member.UserId, out var existing)
                ? existing + delta
                : delta;
        }
    }

    private int CountEligiblePlayersForNewHand() =>
        _seats.Count(seat => seat.Occupied && seat.Stack > 0 && !seat.WaitingForNextHand);

    private int CountNonFoldedInHand() =>
        _seats.Count(seat => seat.Occupied && seat.ParticipatedInCurrentHand && !seat.HasFolded);

    private int CountPlayersAbleToBet() =>
        _seats.Count(seat => seat.Occupied && seat.ParticipatedInCurrentHand && !seat.HasFolded && !seat.IsAllIn);

    private bool IsBettingStreet() =>
        _street is PokerStreet.Preflop or PokerStreet.Flop or PokerStreet.Turn or PokerStreet.River;

    private PokerServerMessage CreateSnapshotEvent(Guid userId)
    {
        var member = _members.GetValueOrDefault(userId);
        var localSeatIndex = member?.SeatIndex ?? -1;
        var localSeat = localSeatIndex >= 0 ? _seats[localSeatIndex] : null;
        var toCall = localSeat is null ? 0 : Math.Max(0, _highestBet - localSeat.CurrentBet);
        var canAct = localSeat is not null && _turnSeat == localSeatIndex && IsBettingStreet()
            && !localSeat.IsDisconnected && !localSeat.HasFolded && !localSeat.IsAllIn;
        var localCanToggleReveal = _street == PokerStreet.Showdown
            && localSeat is not null
            && !localSeat.WaitingForNextHand
            && (localSeat.HasFolded || _showdownWasUncontested);
        var localCardsRevealed = localSeat is not null
            && !localSeat.WaitingForNextHand
            && (_street != PokerStreet.Showdown
                || !localCanToggleReveal
                || member!.ShowdownRevealOverride);
        var snapshot = new PokerRoomSnapshot
        {
            RoomId = _matchId.ToString("D"),
            GameCode = _modeSpec.Code,
            GameKind = _modeSpec.GameKind,
            HandId = _handId,
            AllowBots = _allowBots,
            IsPersistentWallet = IsPersistentWallet,
            IsChipTable = _chipTable,
            ChipMinBuyIn = _chipTable ? ChipMinBuyIn : 0,
            ChipMaxBuyIn = _chipTable ? ChipMaxBuyIn : 0,
            CurrencyKind = _chipTable ? 1 : 0,
            CurrencyLabel = _chipTable ? "fichas" : "moedas",
            MaxSeats = MaxSeats,
            SmallBlind = _smallBlind,
            BigBlind = _bigBlind,
            DefaultBuyIn = _defaultBuyIn,
            CenterBoardSlotCount = _modeSpec.CenterBoardSlotCount,
            PotTotal = _potTotal,
            CurrentHighestBet = _highestBet,
            CallAmountNeeded = toCall,
            MinRaiseToAmount = _highestBet + _minRaiseStep,
            MaxBetToAmount = localSeat is null ? 0 : localSeat.CurrentBet + localSeat.Stack,
            CanCheck = canAct && toCall == 0,
            LocalCanRaise = canAct && localSeat!.CanRaiseThisStreet && CountPlayersAbleToBet() > 1,
            LocalCanToggleReveal = localCanToggleReveal,
            LocalCardsRevealed = localCardsRevealed,
            LocalPlayerReady = localSeat?.IsReadyForNextRound ?? false,
            LocalPlayerDisconnected = localSeat?.IsDisconnected ?? false,
            LocalDisconnectGraceRemaining = localSeat?.DisconnectGraceRemaining ?? 0,
            TurnSecondsRemaining = _turnSeat >= 0 ? _turnSecondsRemaining : 0,
            ShowdownSecondsRemaining = _showdownSecondsRemaining,
            StartCountdownSeconds = _startCountdown.Remaining,
            ReadyPlayersCount = _seats.Count(seat => RequiresReadyConfirmation(seat) && seat.IsReadyForNextRound),
            TotalPlayersCount = _seats.Count(RequiresReadyConfirmation),
            SpectatorCount = _members.Values.Count(memberInfo => memberInfo.IsConnected && memberInfo.IsSpectator),
            LocalPlayerSeated = localSeat is not null,
            LocalSeatIndex = localSeatIndex,
            LocalWalletBalance = _chipTable ? 0 : member?.Wallet ?? 0,
            Street = (int)_street,
            DealerSeat = _dealerSeat,
            SmallBlindSeat = _smallBlindSeat,
            BigBlindSeat = _bigBlindSeat,
            TurnSeat = _turnSeat,
            DealerMessage = _dealerMessage,
            WinnerSummary = _winnerSummary,
            DeckCommitmentHash = _deckCommitmentHash,
            Seats = _seats.Select(seat => CreateSeatSnapshot(
                seat,
                localSeatIndex,
                localCardsRevealed,
                _showdownWasUncontested)).ToArray(),
            RankedVote = _ranked.CreateSnapshot(userId, _allowBots, SeatedHumanIds(), BotsSeated()),
            Scenery = Scenery,
            RoundStats = _lastRoundStats.Select(stat => stat.ToSnapshot(
                localSeatIndex,
                localCardsRevealed,
                _showdownWasUncontested)).ToArray(),
            CommunityCards = _communityCards.ToArray(),
            DealtDeckIndices = _dealtDeckIndices.ToArray()
        };

        return new PokerServerMessage
        {
            Type = "snapshot",
            Snapshot = snapshot,
            PrivateHoleCards = localSeat?.HoleCards.ToArray() ?? []
        };
    }

    private PokerSeatSnapshot CreateSeatSnapshot(
        Player seat,
        int localSeatIndex,
        bool localCardsRevealed,
        bool showdownWasUncontested)
    {
        var showCards = _street == PokerStreet.Showdown
            && seat.ParticipatedInCurrentHand
            && (seat.SeatIndex == localSeatIndex
                ? localCardsRevealed
                : !seat.HasFolded && !showdownWasUncontested);
        return new PokerSeatSnapshot
        {
            SeatIndex = seat.SeatIndex,
            Occupied = seat.Occupied,
            IsBot = seat.IsBot,
            PlayerId = seat.PlayerId,
            DisplayName = seat.DisplayName,
            AvatarId = seat.AvatarId,
            VictoryAnimId = seat.VictoryAnimId,
            Stack = seat.Stack,
            CurrentBet = seat.CurrentBet,
            TotalHandContribution = seat.TotalHandContribution,
            IsDealer = seat.SeatIndex == _dealerSeat,
            IsSmallBlind = seat.SeatIndex == _smallBlindSeat,
            IsBigBlind = seat.SeatIndex == _bigBlindSeat,
            IsActiveTurn = seat.SeatIndex == _turnSeat,
            HasFolded = seat.HasFolded,
            IsAllIn = seat.IsAllIn,
            IsWinner = seat.IsWinner,
            WaitingForNextHand = seat.WaitingForNextHand,
            IsLocalPlayer = seat.SeatIndex == localSeatIndex,
            IsDisconnected = seat.IsDisconnected,
            IsReadyForNextRound = seat.IsReadyForNextRound,
            DisconnectGraceRemaining = seat.DisconnectGraceRemaining,
            TurnSecondsRemaining = seat.SeatIndex == _turnSeat ? _turnSecondsRemaining : 0,
            HoleCardCount = seat.HoleCards.Count,
            LastActionLabel = seat.LastActionLabel,
            RevealedCards = showCards
                ? seat.HoleCards.ToArray()
                : []
        };
    }

    private PokerCommandResult DirectStatus(string message) =>
        new(false, TableGameSupport.CreateDirectStatus(message));

    private static byte[] Serialize(PokerServerMessage message) =>
        TableGameSupport.Serialize(message);

    private static string NormalizeDisplayName(string? displayName, Guid userId) =>
        TableGameSupport.NormalizeDisplayName(displayName, userId);

    private static string SanitizeToken(string? value, string fallback, int maxLength) =>
        TableGameSupport.SanitizeToken(value, fallback, maxLength);

    private static string ComputeDeckHash(IReadOnlyList<PokerCard> deck, string salt) =>
        TableGameSupport.ComputeDeckHash(deck, salt);

    private static string RankLabel(int rank) =>
        TableGameSupport.RankLabel(rank);

    public static (long Score, string DisplayName) EvaluateHandForMode(
        string gameMode,
        IReadOnlyList<PokerCard> hole,
        IReadOnlyList<PokerCard> community)
    {
        CardGameModeCatalog.TryNormalize(gameMode, out var spec);
        var isShortDeck = spec.Code == CardGameModeCatalog.ShortDeck.Code;
        var evaluated = spec.Code == CardGameModeCatalog.Omaha.Code
            ? EvaluateOmahaBestHand(hole, community, isShortDeck)
            : EvaluateHoldemBestHand(hole, community, isShortDeck);
        return (evaluated.Score, evaluated.DisplayName);
    }

    private EvaluatedHand EvaluateBestHand(IReadOnlyList<PokerCard> hole, IReadOnlyList<PokerCard> community)
    {
        var isShortDeck = _modeSpec.Code == CardGameModeCatalog.ShortDeck.Code;
        return _modeSpec.Code == CardGameModeCatalog.Omaha.Code
            ? EvaluateOmahaBestHand(hole, community, isShortDeck)
            : EvaluateHoldemBestHand(hole, community, isShortDeck);
    }

    private static EvaluatedHand EvaluateHoldemBestHand(
        IReadOnlyList<PokerCard> hole,
        IReadOnlyList<PokerCard> community,
        bool isShortDeck)
    {
        var cards = hole.Concat(community).ToArray();
        if (cards.Length < 5)
        {
            return new EvaluatedHand(0, cards.Length == 0 ? "Carta Alta" : "Carta Alta " + RankLabel(cards.Max(card => card.Rank)));
        }

        EvaluatedHand? best = null;
        for (var a = 0; a < cards.Length - 4; a++)
        for (var b = a + 1; b < cards.Length - 3; b++)
        for (var c = b + 1; c < cards.Length - 2; c++)
        for (var d = c + 1; d < cards.Length - 1; d++)
        for (var e = d + 1; e < cards.Length; e++)
        {
            var hand = EvaluateFive([cards[a], cards[b], cards[c], cards[d], cards[e]], isShortDeck);
            if (best is null || hand.Score > best.Value.Score)
            {
                best = hand;
            }
        }

        return best!.Value;
    }

    private static EvaluatedHand EvaluateOmahaBestHand(
        IReadOnlyList<PokerCard> hole,
        IReadOnlyList<PokerCard> community,
        bool isShortDeck)
    {
        if (hole.Count < 2 || community.Count < 3)
        {
            var maxRank = hole.Concat(community).Select(card => card.Rank).DefaultIfEmpty(0).Max();
            return new EvaluatedHand(0, maxRank <= 0 ? "Carta Alta" : "Carta Alta " + RankLabel(maxRank));
        }

        EvaluatedHand? best = null;
        for (var h1 = 0; h1 < hole.Count - 1; h1++)
        for (var h2 = h1 + 1; h2 < hole.Count; h2++)
        for (var c1 = 0; c1 < community.Count - 2; c1++)
        for (var c2 = c1 + 1; c2 < community.Count - 1; c2++)
        for (var c3 = c2 + 1; c3 < community.Count; c3++)
        {
            var hand = EvaluateFive([hole[h1], hole[h2], community[c1], community[c2], community[c3]], isShortDeck);
            if (best is null || hand.Score > best.Value.Score)
            {
                best = hand;
            }
        }

        return best!.Value;
    }

    private static EvaluatedHand EvaluateFive(PokerCard[] cards, bool isShortDeck)
    {
        var ranks = cards.Select(card => card.Rank).OrderDescending().ToArray();
        var groups = ranks.GroupBy(rank => rank)
            .Select(group => (Rank: group.Key, Count: group.Count()))
            .OrderByDescending(group => group.Count)
            .ThenByDescending(group => group.Rank)
            .ToArray();
        var isFlush = cards.All(card => card.Suit == cards[0].Suit);
        var straightHigh = StraightHigh(ranks, isShortDeck);
        int category;
        int[] tie;
        string label;

        if (isFlush && straightHigh > 0)
        {
            category = 8;
            tie = [straightHigh];
            label = straightHigh == 14 ? "Royal Flush" : "Straight Flush";
        }
        else if (groups[0].Count == 4)
        {
            category = 7;
            tie = [groups[0].Rank, groups[1].Rank];
            label = "Quadra de " + RankLabel(groups[0].Rank);
        }
        else if (isShortDeck && isFlush)
        {
            category = 6;
            tie = ranks;
            label = "Flush";
        }
        else if (groups[0].Count == 3 && groups[1].Count == 2)
        {
            category = isShortDeck ? 5 : 6;
            tie = [groups[0].Rank, groups[1].Rank];
            label = "Full House";
        }
        else if (isFlush)
        {
            category = 5;
            tie = ranks;
            label = "Flush";
        }
        else if (straightHigh > 0)
        {
            category = 4;
            tie = [straightHigh];
            label = "Sequência";
        }
        else if (groups[0].Count == 3)
        {
            category = 3;
            tie = [groups[0].Rank, .. groups.Skip(1).Select(group => group.Rank).OrderDescending()];
            label = "Trinca de " + RankLabel(groups[0].Rank);
        }
        else if (groups[0].Count == 2 && groups[1].Count == 2)
        {
            category = 2;
            tie = [groups[0].Rank, groups[1].Rank, groups[2].Rank];
            label = "Dois Pares";
        }
        else if (groups[0].Count == 2)
        {
            category = 1;
            tie = [groups[0].Rank, .. groups.Skip(1).Select(group => group.Rank).OrderDescending()];
            label = "Par de " + RankLabel(groups[0].Rank);
        }
        else
        {
            category = 0;
            tie = ranks;
            label = "Carta Alta " + RankLabel(ranks[0]);
        }

        long score = (long)category << 24;
        for (var i = 0; i < Math.Min(5, tie.Length); i++)
        {
            score |= (long)tie[i] << (16 - 4 * i);
        }

        return new EvaluatedHand(score, label);
    }

    private static int StraightHigh(int[] descendingRanks, bool isShortDeck)
    {
        var unique = descendingRanks.Distinct().OrderDescending().ToArray();
        if (unique.Length < 5)
        {
            return 0;
        }

        for (var start = 0; start <= unique.Length - 5; start++)
        {
            if (unique[start] - unique[start + 4] == 4)
            {
                return unique[start];
            }
        }

        if (isShortDeck)
        {
            return unique.Contains(14) && unique.Contains(9) && unique.Contains(8)
                && unique.Contains(7) && unique.Contains(6)
                ? 9
                : 0;
        }

        return unique.Contains(14) && unique.Contains(5) && unique.Contains(4)
            && unique.Contains(3) && unique.Contains(2)
            ? 5
            : 0;
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private enum PokerStreet
    {
        WaitingForPlayers,
        ShufflingAndDealing,
        Preflop,
        Flop,
        Turn,
        River,
        Showdown
    }

    private enum PokerAction
    {
        Fold,
        Check,
        Call,
        Bet,
        Raise,
        AllIn
    }

    private sealed class Member(Guid userId, string displayName, bool isSpectator, long startingCoins)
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

    private sealed class Player(int seatIndex)
    {
        public int SeatIndex { get; } = seatIndex;
        public Guid? UserId { get; set; }
        public string PlayerId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string AvatarId { get; set; } = string.Empty;
        public string VictoryAnimId { get; set; } = string.Empty;
        public bool Occupied { get; set; }
        public bool IsBot { get; set; }
        public Guid? ChipSessionId { get; set; }
        public long Stack { get; set; }
        public long HandStartStack { get; set; }
        public long CurrentBet { get; set; }
        public long TotalHandContribution { get; set; }
        public bool ParticipatedInCurrentHand { get; set; }
        public bool HasFolded { get; set; }
        public bool IsAllIn { get; set; }
        public bool IsWinner { get; set; }
        public bool WaitingForNextHand { get; set; }
        public bool ActedThisStreet { get; set; }
        public bool CanRaiseThisStreet { get; set; }
        public bool IsDisconnected { get; set; }
        public bool IsReadyForNextRound { get; set; }
        public bool LeaveAfterHand { get; set; }
        public float DisconnectGraceRemaining { get; set; }
        public string LastActionLabel { get; set; } = string.Empty;
        public string FinalHandDescription { get; set; } = string.Empty;
        public List<PokerCard> HoleCards { get; } = new(2);

        public void Reset()
        {
            UserId = null;
            PlayerId = string.Empty;
            DisplayName = string.Empty;
            AvatarId = string.Empty;
            VictoryAnimId = string.Empty;
            Occupied = false;
            IsBot = false;
            ChipSessionId = null;
            Stack = 0;
            HandStartStack = 0;
            CurrentBet = 0;
            TotalHandContribution = 0;
            ParticipatedInCurrentHand = false;
            HasFolded = false;
            IsAllIn = false;
            IsWinner = false;
            WaitingForNextHand = false;
            ActedThisStreet = false;
            CanRaiseThisStreet = false;
            IsDisconnected = false;
            IsReadyForNextRound = false;
            LeaveAfterHand = false;
            DisconnectGraceRemaining = 0;
            LastActionLabel = string.Empty;
            FinalHandDescription = string.Empty;
            HoleCards.Clear();
        }
    }

    private sealed class RoundStat
    {
        public int SeatIndex { get; init; }
        public string DisplayName { get; init; } = string.Empty;
        public bool IsBot { get; init; }
        public bool HasFolded { get; init; }
        public bool IsWinner { get; init; }
        public long TotalBet { get; init; }
        public long NetDelta { get; init; }
        public long FinalStack { get; init; }
        public string StatusLabel { get; init; } = string.Empty;
        public string HandDescription { get; init; } = string.Empty;
        public PokerCard[] Cards { get; init; } = [];
        public bool Ready { get; set; }

        public PokerRoundPlayerStat ToSnapshot(
            int localSeatIndex,
            bool localCardsRevealed,
            bool showdownWasUncontested)
        {
            var revealCards = SeatIndex == localSeatIndex
                ? localCardsRevealed
                : !HasFolded && !showdownWasUncontested;
            return new PokerRoundPlayerStat
            {
                SeatIndex = SeatIndex,
                DisplayName = DisplayName,
                IsBot = IsBot,
                IsLocalPlayer = SeatIndex == localSeatIndex,
                IsWinner = IsWinner,
                IsReadyForNextRound = Ready,
                TotalBet = TotalBet,
                NetDelta = NetDelta,
                FinalStack = FinalStack,
                StatusLabel = StatusLabel,
                HandDescription = revealCards ? HandDescription : "Cartas escondidas",
                RevealedCards = revealCards ? Cards : []
            };
        }
    }

    private readonly record struct EvaluatedHand(long Score, string DisplayName);
}
