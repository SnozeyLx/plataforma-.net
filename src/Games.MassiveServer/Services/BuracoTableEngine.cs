namespace Games.MassiveServer.Services;

/// <summary>
/// Buraco rules shared by the engine, its bots and the tests: two 52-card decks (no jokers, the 2s are wild),
/// melds are sequences of one suit, a canastra has 7+ cards (limpa without a wild).
/// </summary>
public static class BuracoRules
{
    public const int WildRank = 2;
    public const int AceRank = 14;
    public const int CanastraSize = 7;
    public const int CleanCanastraBonus = 200;
    public const int DirtyCanastraBonus = 100;
    public const int GoOutBonus = 100;
    public const int NoMortoPenalty = 100;

    public static List<PokerCard> CreateDeck()
    {
        var deck = new List<PokerCard>(104);
        for (var copy = 0; copy < 2; copy++)
        {
            for (var suit = 0; suit < 4; suit++)
            {
                for (var rank = 2; rank <= AceRank; rank++)
                {
                    deck.Add(new PokerCard { Suit = suit, Rank = rank, DeckIndex = deck.Count });
                }
            }
        }

        return deck;
    }

    /// <summary>Points of a card on the table (or against the team when left in a hand): A 15, 2 and 8–K 10, 3–7 5.</summary>
    public static int CardPoints(PokerCard card) => card.Rank switch
    {
        AceRank => 15,
        WildRank => 10,
        >= 8 => 10,
        _ => 5
    };

    public static string CardLabel(PokerCard card) =>
        TableGameSupport.RankLabel(card.Rank) + TableGameSupport.SuitSymbol(card.Suit);

    /// <summary>
    /// Arranges <paramref name="cards"/> as a sequence of one suit (3+ cards, at most one wild 2; the ace goes low
    /// or high, never around the corner). A 2 of the meld's suit may stand in its own place (A-2-3). Prefers a
    /// clean arrangement. Returns false when the cards do not form a meld.
    /// </summary>
    public static bool TryArrange(IReadOnlyList<PokerCard> cards, out PokerCard[] ordered, out bool clean)
    {
        ordered = [];
        clean = false;
        if (cards.Count < 3)
        {
            return false;
        }

        var naturals = cards.Where(card => card.Rank != WildRank).ToList();
        var twos = cards.Where(card => card.Rank == WildRank).ToList();
        var suit = naturals.Count > 0 ? naturals[0].Suit : twos[0].Suit;
        if (naturals.Any(card => card.Suit != suit))
        {
            return false;
        }

        var ownTwo = twos.FirstOrDefault(card => card.Suit == suit);
        var twoOptions = ownTwo is null ? new PokerCard?[] { null } : new PokerCard?[] { ownTwo, null };
        foreach (var naturalTwo in twoOptions)
        {
            var wilds = twos.Where(card => !ReferenceEquals(card, naturalTwo)).ToList();
            if (wilds.Count > 1)
            {
                continue;
            }

            foreach (var aceHigh in new[] { true, false })
            {
                var placed = naturals.Select(card => (Value: card.Rank == AceRank && !aceHigh ? 1 : card.Rank, Card: card)).ToList();
                if (naturalTwo is not null)
                {
                    placed.Add((WildRank, naturalTwo));
                }

                if (placed.Count == 0 || placed.Select(entry => entry.Value).Distinct().Count() != placed.Count)
                {
                    continue;
                }

                placed.Sort((a, b) => a.Value.CompareTo(b.Value));
                var low = placed[0].Value;
                var high = placed[^1].Value;
                var gaps = high - low + 1 - placed.Count;
                if (gaps > wilds.Count || (gaps == 0 && wilds.Count == 1 && low <= 1 && high >= AceRank))
                {
                    continue;
                }

                var sequence = new List<PokerCard>(cards.Count);
                for (var i = 0; i < placed.Count; i++)
                {
                    if (i > 0 && placed[i].Value - placed[i - 1].Value == 2)
                    {
                        sequence.Add(wilds[0]);
                    }

                    sequence.Add(placed[i].Card);
                }

                if (gaps == 0 && wilds.Count == 1)
                {
                    if (high < AceRank) sequence.Add(wilds[0]);
                    else sequence.Insert(0, wilds[0]);
                }

                ordered = sequence.ToArray();
                clean = wilds.Count == 0;
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Authoritative Buraco table (1x1 or 2x2; partners sit across: seats 0 and 2 are team A, 1 and 3 team B).
/// <para>
/// Every turn: draw from the monte or take the whole lixo, lay down / extend the team's melds, then discard one card.
/// Emptying the hand the first time hands the team its morto (11 cards). Going out ("bater") needs the morto already
/// taken and a canastra limpa. Scoring when the round ends: melded cards (+), canastras (+200 limpa / +100 suja),
/// batida (+100), cards left in hand (−) and a team that never took its morto (−100). Every player puts the table's
/// stake in the pot; the team with more points splits it.
/// </para>
/// Commands: <c>action</c> with ActionType 0 = comprar, 1 = pegar o lixo, 2 = baixar jogo (Cards), 3 = encaixar no
/// jogo TargetAmount (Cards), 4 = descartar a carta TargetAmount; <c>stakevote</c> (TargetAmount).
/// </summary>
public sealed class BuracoTableEngine : ITableGameEngine, IRoundStakeTable
{
    public const int MaxSeats = 4;
    public const int HandSize = 11;
    public const long DefaultStake = 20;

    public const int ActionDraw = 0;
    public const int ActionTakeDiscard = 1;
    public const int ActionMeld = 2;
    public const int ActionExtend = 3;
    public const int ActionDiscard = 4;

    public static readonly long[] StakeOptions = [10, 20, 50, 100, 200, 500];

    private const float TurnTimeLimitSeconds = 45f;
    private const float DisconnectGraceSeconds = 30f;
    private const float ShufflePhaseSeconds = 1.4f;
    private const float BotThinkSeconds = 1.1f;
    private const float ShowdownSeconds = 25f;
    private const int BuyInRounds = 15;
    private static readonly string[] TeamNames = ["Time A", "Time B"];

    private readonly Guid _matchId;
    private bool _allowBots;
    private readonly RankedTableSwitch _ranked = new();
    private readonly RoundStakeVote _stakeVote;
    private readonly Seat[] _seats = Enumerable.Range(0, MaxSeats).Select(index => new Seat(index)).ToArray();
    private readonly Dictionary<Guid, TableMemberState> _members = [];
    private readonly List<PokerCard> _stock = new(104);
    private readonly List<PokerCard> _discard = new(104);
    private readonly List<List<PokerCard>> _mortos = [];
    private readonly List<Meld> _melds = [];
    private readonly bool[] _tookMorto = new bool[2];
    private readonly List<PokerRoundPlayerStat> _lastRoundStats = [];
    private readonly Dictionary<Guid, long> _pendingWalletDeltas = [];
    private readonly Random _random = new();

    private int _handCounter;
    private readonly BotOnlyRounds _botRounds = new();
    private int _botCounter;
    private int _dealerSeat = -1;
    private int _turnSeat = -1;
    private bool _drewThisTurn;
    private long _potTotal;
    private int[] _finalScores = new int[2];
    private float _phaseTimer;
    private float _turnSecondsRemaining;
    private float _showdownSecondsRemaining;
    private float _botThinkRemaining;
    private string _handId = string.Empty;
    private string _serverSalt = string.Empty;
    private string _deckCommitmentHash = string.Empty;
    private string _dealerMessage = "Aguardando jogadores para a primeira rodada de Buraco...";
    private readonly TableStartCountdown _startCountdown = new();
    private string _winnerSummary = string.Empty;
    private RoundPhase _phase = RoundPhase.WaitingForPlayers;

    public BuracoTableEngine(Guid matchId, bool allowBots, long roundStake = DefaultStake)
    {
        _matchId = matchId;
        _allowBots = allowBots;
        _stakeVote = new RoundStakeVote(StakeOptions, DefaultStake, roundStake);
    }

    public bool IsPersistentWallet => !_allowBots;

    public bool AllowBots => _allowBots;

    public int SeatIndexOf(Guid userId) => _members.TryGetValue(userId, out var member) ? member.SeatIndex : -1;

    public int SeatedCount => _seats.Count(seat => seat.Occupied);

    public int SeatedHumanCount => _seats.Count(seat => seat.Occupied && !seat.IsBot);

    public bool RankedSwitchAwaitingBalances => _ranked.AwaitingBalances;

    public IReadOnlyList<Guid> WalletMemberIds =>
        _members.Values.Where(member => !member.IsSpectator).Select(member => member.UserId).ToArray();

    public long RoundStake => _stakeVote.Stake;

    public string Scenery { get; set; } = RoomSceneries.Default;

    public static long NormalizeStake(long stake) => Array.IndexOf(StakeOptions, stake) >= 0 ? stake : DefaultStake;

    private long Stake => _stakeVote.Stake;

    private long DefaultBuyIn => Stake * BuyInRounds;

    private static int TeamOf(int seatIndex) => seatIndex % 2;

    // ------------------------------------------------------------------ ranked ("valer moedas") switch

    public void ProvideRankedBalances(IReadOnlyDictionary<Guid, long>? balances)
    {
        _ranked.ProvideBalances(balances);
        if (balances is null)
        {
            _dealerMessage = "Não foi possível confirmar os saldos. Votem novamente para valer moedas.";
        }
    }

    private Guid[] SeatedHumanIds() =>
        _members.Values.Where(member => member.SeatIndex >= 0 && !member.IsSpectator).Select(member => member.UserId).ToArray();

    private bool BotsSeated() => _seats.Any(seat => seat.Occupied && seat.IsBot);

    private bool BetweenRounds => _phase is RoundPhase.WaitingForPlayers or RoundPhase.Showdown;

    private PokerCommandResult ToggleRankedVote(TableMemberState member)
    {
        var error = _ranked.ToggleVote(member.UserId, _allowBots, SeatedHumanIds(), BotsSeated());
        if (error is not null)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus(error));
        }

        if (_ranked.Requested)
        {
            _dealerMessage = "Todos votaram! A mesa passa a valer moedas ao fim da rodada.";
        }

        return new PokerCommandResult(true);
    }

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

        if (!BetweenRounds || _ranked.Balances is not { } balances)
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

        foreach (var member in _members.Values.Where(member => !member.IsSpectator))
        {
            var persisted = Math.Max(0, balances[member.UserId]);
            if (member.SeatIndex >= 0)
            {
                var seat = _seats[member.SeatIndex];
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

    // ------------------------------------------------------------------ members

    public void AddMember(Guid userId, string displayName, bool isSpectator, long startingCoins = TableGameSupport.DefaultStarterCoins)
    {
        var normalizedCoins = Math.Max(0, startingCoins);
        if (!_members.TryGetValue(userId, out var member))
        {
            member = new TableMemberState(userId, displayName, isSpectator, normalizedCoins);
            _members.Add(userId, member);
        }
        else if (member.SeatIndex < 0)
        {
            member.Wallet = normalizedCoins;
            member.PersistedTotalCoins = normalizedCoins;
        }

        member.DisplayName = TableGameSupport.NormalizeDisplayName(displayName, userId);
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
        if (_phase == RoundPhase.Playing && _turnSeat == seat.SeatIndex)
        {
            AutoActOnTimeout(seat, "Desconectou na vez");
        }
    }

    public PokerCommandResult HandleCommand(Guid userId, PokerClientCommand command)
    {
        if (!_members.TryGetValue(userId, out var member) || !member.IsConnected)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Sua conexão não está mais associada a esta mesa."));
        }

        if (command.Type.Equals("snapshot", StringComparison.OrdinalIgnoreCase))
        {
            return new PokerCommandResult(false, CreateSnapshotMessage(userId));
        }

        if (member.IsSpectator)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Observadores não podem alterar a mesa."));
        }

        return command.Type.ToLowerInvariant() switch
        {
            "sit" => Sit(member, command),
            "stand" => Stand(member),
            "action" => ApplyPlayerAction(member, command),
            "addbot" => AddBot(),
            "removebot" => RemoveBot(command.SeatIndex),
            "advanceshowdown" => AdvanceShowdown(member),
            "rankedvote" => ToggleRankedVote(member),
            "stakevote" => VoteStake(member, command.TargetAmount),
            "replay" => new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Replay indisponível no Buraco.")),
            "toggle-reveal" => new PokerCommandResult(false),
            _ => new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Comando desconhecido."))
        };
    }

    public byte[] CreateSnapshotMessage(Guid userId) => TableGameSupport.Serialize(CreateSnapshotEvent(userId));

    public IReadOnlyList<PokerWalletSettlement> DrainPendingWalletSettlements() =>
        TableGameSupport.DrainPendingWalletSettlements(_allowBots, _pendingWalletDeltas);

    public bool Tick(float deltaSeconds)
    {
        if (deltaSeconds <= 0f)
        {
            return false;
        }

        var changed = UpdateRankedSwitch();
        changed |= SyncStakeVote();
        foreach (var seat in _seats.Where(seat => seat.Occupied && !seat.IsBot && seat.IsDisconnected))
        {
            seat.DisconnectGraceRemaining = Math.Max(0f, seat.DisconnectGraceRemaining - deltaSeconds);
            if (seat.DisconnectGraceRemaining <= 0f)
            {
                EvictDisconnectedSeat(seat);
                changed = true;
            }
        }

        switch (_phase)
        {
            case RoundPhase.Shuffling:
                _phaseTimer = Math.Max(0f, _phaseTimer - deltaSeconds);
                if (_phaseTimer > 0f)
                {
                    return changed;
                }

                DealAfterShuffle();
                return true;

            case RoundPhase.Showdown:
                _showdownSecondsRemaining = Math.Max(0f, _showdownSecondsRemaining - deltaSeconds);
                if (_showdownSecondsRemaining <= 0f || AreAllHumansReadyForNextRound())
                {
                    FinishShowdownAndPrepareNext();
                    return true;
                }

                if (ShowdownSeconds - _showdownSecondsRemaining >= TableGameSupport.BustedLeaveSeconds && RemoveBustedPracticeHumans())
                {
                    return true;
                }

                return changed;

            case RoundPhase.Playing:
                break;

            case RoundPhase.WaitingForPlayers:
                var playable = TeamsReady(out var waiting);
                return _startCountdown.Advance(playable, TableStartCountdown.RosterOf(_seats.Select(seat => seat.Occupied)),
                    deltaSeconds, waiting, ref _dealerMessage, BeginRoundIfReady) | changed;

            default:
                return changed;
        }

        var active = _turnSeat >= 0 ? _seats[_turnSeat] : null;
        if (active is null || !active.Occupied || !active.ParticipatedInCurrentHand)
        {
            return changed;
        }

        _turnSecondsRemaining = Math.Max(0f, _turnSecondsRemaining - deltaSeconds);
        if (_turnSecondsRemaining <= 0f)
        {
            AutoActOnTimeout(active, "Tempo esgotado");
            return true;
        }

        if (!active.IsBot)
        {
            return changed;
        }

        _botThinkRemaining = Math.Max(0f, _botThinkRemaining - deltaSeconds);
        if (_botThinkRemaining > 0f)
        {
            return changed;
        }

        try
        {
            ExecuteBotTurn(active);
        }
        catch (Exception)
        {
            // The bot logic failed: draw and discard so the table never stalls on it.
            AutoActOnTimeout(active, "Jogou rápido");
        }

        return true;
    }

    // ------------------------------------------------------------------ seats

    private PokerCommandResult Sit(TableMemberState member, PokerClientCommand command)
    {
        if (_ranked.Requested)
        {
            return Error("A mesa está passando a valer moedas. Sente-se quando a próxima rodada começar.");
        }

        if (member.SeatIndex >= 0)
        {
            return Error("Você já está sentado na mesa.");
        }

        var requested = command.SeatIndex;
        var seatIndex = requested >= 0 && requested < MaxSeats && !_seats[requested].Occupied ? requested : PreferredFreeSeat();
        if (seatIndex < 0)
        {
            return Error("Todos os assentos estão ocupados.");
        }

        if (member.Wallet < Stake)
        {
            return Error("Saldo insuficiente: a rodada vale " + Stake + " moedas.");
        }

        // Sempre senta com tudo: moedas de treino (mesa com bots) ou o saldo real (mesa valendo).
        var buyIn = member.Wallet;
        member.Wallet = 0;
        member.SeatIndex = seatIndex;
        _seats[seatIndex].ResetForOccupant(
            isBot: false,
            playerId: member.UserId.ToString("D"),
            displayName: member.DisplayName,
            avatarId: TableGameSupport.SanitizeToken(command.AvatarId, "avatar_default", 48),
            victoryAnimId: TableGameSupport.SanitizeToken(command.VictoryAnimId, "victory_cheers", TableGameSupport.SeatAnimsMaxLength),
            stack: buyIn,
            waitingForNextHand: _phase != RoundPhase.WaitingForPlayers);

        return new PokerCommandResult(true); // an idle table starts after the countdown (Tick)
    }

    /// <summary>Fills the team with fewer players first, so 1x1 and 2x2 come together naturally.</summary>
    private int PreferredFreeSeat()
    {
        var teamA = _seats.Count(seat => seat.Occupied && TeamOf(seat.SeatIndex) == 0);
        var teamB = _seats.Count(seat => seat.Occupied && TeamOf(seat.SeatIndex) == 1);
        var team = teamB < teamA ? 1 : 0;
        var index = Array.FindIndex(_seats, seat => !seat.Occupied && TeamOf(seat.SeatIndex) == team);
        return index >= 0 ? index : Array.FindIndex(_seats, seat => !seat.Occupied);
    }

    private PokerCommandResult Stand(TableMemberState member)
    {
        if (member.SeatIndex < 0)
        {
            return Error("Você não está sentado.");
        }

        var seat = _seats[member.SeatIndex];
        member.Wallet = TableGameSupport.SafeAdd(member.Wallet, seat.Stack);
        member.SeatIndex = -1;
        if (_allowBots && member.Wallet < Stake)
        {
            member.Wallet = TableGameSupport.PracticeCoins;
        }
        _stakeVote.Withdraw(member.UserId);
        RemoveSeat(seat, "Saiu da mesa");
        RecordWalletSettlements();
        return new PokerCommandResult(true);
    }

    private PokerCommandResult AddBot()
    {
        if (!_allowBots)
        {
            return Error("Bots desativados nesta sala.");
        }

        if (_ranked.Requested)
        {
            return Error("Todos votaram para valer moedas. Bots não podem entrar.");
        }

        var seatIndex = PreferredFreeSeat();
        if (seatIndex < 0)
        {
            return Error("Todos os assentos estão ocupados.");
        }

        _botCounter++;
        _seats[seatIndex].ResetForOccupant(
            isBot: true,
            playerId: "bot-" + _botCounter,
            displayName: "Bot Buraco #" + _botCounter,
            avatarId: "bot_" + (_botCounter % 5),
            victoryAnimId: "victory_cheers",
            stack: Math.Max(DefaultBuyIn, TableGameSupport.PracticeCoins),
            waitingForNextHand: _phase != RoundPhase.WaitingForPlayers);

        return new PokerCommandResult(true); // an idle table starts after the countdown (Tick)
    }

    private PokerCommandResult RemoveBot(int requestedSeatIndex)
    {
        if (!_allowBots)
        {
            return Error("Bots desativados nesta sala.");
        }

        var seat = requestedSeatIndex >= 0 && requestedSeatIndex < MaxSeats && _seats[requestedSeatIndex].IsBot
            ? _seats[requestedSeatIndex]
            : _seats.FirstOrDefault(candidate => candidate.Occupied && candidate.IsBot);
        if (seat is null)
        {
            return Error("Nenhum bot sentado.");
        }

        RemoveSeat(seat, "Bot removido");
        return new PokerCommandResult(true);
    }

    private void EvictDisconnectedSeat(Seat seat)
    {
        var owner = _members.Values.FirstOrDefault(member => member.SeatIndex == seat.SeatIndex);
        if (owner is not null)
        {
            owner.Wallet = TableGameSupport.SafeAdd(owner.Wallet, seat.Stack);
            owner.SeatIndex = -1;
            _stakeVote.Withdraw(owner.UserId);
        }

        RemoveSeat(seat, "Desconexão na rodada");
        RecordWalletSettlements();
    }

    /// <summary>
    /// Empties a seat. A team left without players mid-round loses it (the other team takes the pot); otherwise the
    /// leaver's cards go under the monte and the partner carries on.
    /// </summary>
    private void RemoveSeat(Seat seat, string reason)
    {
        var wasPlaying = _phase == RoundPhase.Playing && seat.ParticipatedInCurrentHand;
        var hadTurn = wasPlaying && _turnSeat == seat.SeatIndex;
        if (wasPlaying)
        {
            _stock.InsertRange(0, seat.Hand);
        }

        seat.Clear();
        if (!wasPlaying)
        {
            if (_phase != RoundPhase.Showdown && !TeamsReady(out _))
            {
                ResetToWaiting("Aguardando jogadores para a próxima rodada de Buraco...");
            }

            return;
        }

        var team = TeamOf(seat.SeatIndex);
        if (!Participants().Any(candidate => TeamOf(candidate.SeatIndex) == team))
        {
            if (!Participants().Any())
            {
                ResetToWaiting("Aguardando jogadores para a próxima rodada de Buraco...");
                return;
            }

            EndRound(goOutSeat: null, forfeitTeam: team, reason.ToLowerInvariant());
            return;
        }

        if (hadTurn)
        {
            StartTurn(NextSeatFrom(seat.SeatIndex));
        }
    }

    // ------------------------------------------------------------------ stake vote

    private PokerCommandResult VoteStake(TableMemberState member, long proposed)
    {
        if (member.SeatIndex < 0)
        {
            return Error("Sente-se para votar no valor da rodada.");
        }

        var error = _stakeVote.Vote(member.UserId, member.DisplayName, proposed, out var announcement);
        if (error is not null)
        {
            return new PokerCommandResult(false, error.Length == 0 ? null : TableGameSupport.CreateDirectStatus(error));
        }

        if (announcement is not null)
        {
            _dealerMessage = announcement;
        }

        SyncStakeVote();
        return new PokerCommandResult(true);
    }

    private bool SyncStakeVote()
    {
        var changed = _stakeVote.Sync(SeatedHumanIds(), BetweenRounds, out var announcement);
        if (announcement is not null)
        {
            _dealerMessage = announcement;
        }

        return changed;
    }

    // ------------------------------------------------------------------ round flow

    /// <summary>1x1 or 2x2 with every player able to pay the stake.</summary>
    private bool TeamsReady(out string waitingMessage)
    {
        var teamA = _seats.Count(seat => seat.Occupied && TeamOf(seat.SeatIndex) == 0 && seat.Stack >= Stake);
        var teamB = _seats.Count(seat => seat.Occupied && TeamOf(seat.SeatIndex) == 1 && seat.Stack >= Stake);
        waitingMessage = teamA == 0 || teamB == 0
            ? "Aguardando mais um jogador para começar o Buraco..."
            : teamA != teamB
                ? "Times desequilibrados (" + teamA + "x" + teamB + "). Aguarde mais um jogador ou adicione um bot."
                : string.Empty;
        return waitingMessage.Length == 0;
    }

    private void BeginRoundIfReady()
    {
        if (_phase != RoundPhase.WaitingForPlayers)
        {
            return;
        }

        SyncStakeVote();
        if (!TeamsReady(out var waiting))
        {
            _dealerMessage = waiting;
            return;
        }

        if (_botRounds.BotsMustLeave(_allowBots && SeatedHumanCount == 0))
        {
            foreach (var bot in _seats.Where(seat => seat.Occupied && seat.IsBot))
            {
                bot.Clear();
            }

            _dealerMessage = "Os bots saíram: a mesa ficou sem jogadores.";
            return;
        }

        _handCounter++;
        _handId = "buraco-" + _handCounter.ToString("D4");
        _lastRoundStats.Clear();
        _discard.Clear();
        _stock.Clear();
        _mortos.Clear();
        _melds.Clear();
        _tookMorto[0] = _tookMorto[1] = false;
        _finalScores = new int[2];
        _potTotal = 0;
        _winnerSummary = string.Empty;

        foreach (var seat in _seats.Where(seat => seat.Occupied))
        {
            seat.PrepareHand(waiting: seat.Stack < Stake);
        }

        _dealerSeat = NextSeatFrom(_dealerSeat);
        _stock.AddRange(BuracoRules.CreateDeck());
        TableGameSupport.ShuffleWithCommitment(_stock, out _serverSalt, out _deckCommitmentHash);
        _phase = RoundPhase.Shuffling;
        _phaseTimer = ShufflePhaseSeconds;
        _dealerMessage = "Embaralhando os dois baralhos do Buraco...";
    }

    private void DealAfterShuffle()
    {
        foreach (var seat in Participants())
        {
            var ante = Math.Min(seat.Stack, Stake);
            seat.Stack -= ante;
            seat.TotalHandContribution = ante;
            seat.CurrentBet = ante;
            _potTotal += ante;
            seat.LastActionLabel = "Entrou com " + ante;
        }

        for (var round = 0; round < HandSize; round++)
        {
            foreach (var seat in Participants())
            {
                seat.Hand.Add(TakeFromStock());
            }
        }

        for (var morto = 0; morto < 2; morto++)
        {
            _mortos.Add(Enumerable.Range(0, HandSize).Select(_ => TakeFromStock()).ToList());
        }

        foreach (var seat in Participants())
        {
            SortHand(seat);
        }

        _discard.Add(TakeFromStock());
        _phase = RoundPhase.Playing;
        StartTurn(NextSeatFrom(_dealerSeat));
    }

    private PokerCommandResult ApplyPlayerAction(TableMemberState member, PokerClientCommand command)
    {
        if (_phase != RoundPhase.Playing)
        {
            return Error("Aguarde o início da rodada.");
        }

        if (member.SeatIndex < 0 || member.SeatIndex != _turnSeat)
        {
            return Error("Ainda não é a sua vez.");
        }

        if (command.SequenceNumber <= member.LastActionSequence)
        {
            return Error("Ação duplicada ou expirada.");
        }

        member.LastActionSequence = command.SequenceNumber;
        var seat = _seats[member.SeatIndex];
        var error = command.ActionType switch
        {
            ActionDraw => Draw(seat),
            ActionTakeDiscard => TakeDiscardPile(seat),
            ActionMeld => LayDown(seat, command.Cards ?? []),
            ActionExtend => Extend(seat, (int)command.TargetAmount, command.Cards ?? []),
            ActionDiscard => Discard(seat, (int)command.TargetAmount),
            _ => "Ação inválida no Buraco."
        };

        return error is null ? new PokerCommandResult(true) : Error(error);
    }

    private string? Draw(Seat seat)
    {
        if (_drewThisTurn)
        {
            return "Você já comprou nesta vez: baixe jogos ou descarte.";
        }

        if (_stock.Count == 0 && !RefillStockFromMorto())
        {
            EndRound(goOutSeat: null, forfeitTeam: -1, "acabou o monte");
            return null;
        }

        seat.Hand.Add(TakeFromStock());
        SortHand(seat);
        _drewThisTurn = true;
        seat.LastActionLabel = "Comprou do monte";
        _dealerMessage = seat.DisplayName + " comprou do monte.";
        return null;
    }

    private string? TakeDiscardPile(Seat seat)
    {
        if (_drewThisTurn)
        {
            return "Você já comprou nesta vez: baixe jogos ou descarte.";
        }

        if (_discard.Count == 0)
        {
            return "O lixo está vazio: compre do monte.";
        }

        var count = _discard.Count;
        seat.Hand.AddRange(_discard);
        _discard.Clear();
        SortHand(seat);
        _drewThisTurn = true;
        seat.LastActionLabel = "Pegou o lixo (" + count + ")";
        _dealerMessage = seat.DisplayName + " pegou o lixo com " + count + (count == 1 ? " carta." : " cartas.");
        return null;
    }

    private string? LayDown(Seat seat, int[] indices)
    {
        if (!_drewThisTurn)
        {
            return "Compre do monte ou pegue o lixo antes de baixar jogos.";
        }

        if (!TryTakeIndices(seat, indices, out var cards))
        {
            return "Cartas inválidas.";
        }

        if (!BuracoRules.TryArrange(cards, out var ordered, out var clean))
        {
            return "Esse jogo não vale: precisa de 3+ cartas em sequência do mesmo naipe, com no máximo um curinga (2).";
        }

        var team = TeamOf(seat.SeatIndex);
        var leaveError = CheckHandLeft(seat, seat.Hand.Count - cards.Count, team, ordered.Length >= BuracoRules.CanastraSize && clean);
        if (leaveError is not null)
        {
            return leaveError;
        }

        RemoveFromHand(seat, cards);
        _melds.Add(new Meld(team, ordered, clean));
        seat.LastActionLabel = "Baixou " + ordered.Length + " cartas";
        _dealerMessage = seat.DisplayName + " baixou um jogo de " + TableGameSupport.SuitSymbol((ordered.FirstOrDefault(card => card.Rank != BuracoRules.WildRank) ?? ordered[0]).Suit) + ".";
        AfterMeld(seat);
        return null;
    }

    private string? Extend(Seat seat, int meldIndex, int[] indices)
    {
        if (!_drewThisTurn)
        {
            return "Compre do monte ou pegue o lixo antes de encaixar cartas.";
        }

        var team = TeamOf(seat.SeatIndex);
        if (meldIndex < 0 || meldIndex >= _melds.Count || _melds[meldIndex].Team != team)
        {
            return "Escolha um jogo do seu time.";
        }

        if (!TryTakeIndices(seat, indices, out var cards))
        {
            return "Cartas inválidas.";
        }

        var meld = _melds[meldIndex];
        if (!BuracoRules.TryArrange(meld.Cards.Concat(cards).ToList(), out var ordered, out var clean))
        {
            return "Essas cartas não encaixam nesse jogo.";
        }

        var leaveError = CheckHandLeft(seat, seat.Hand.Count - cards.Count, team, ordered.Length >= BuracoRules.CanastraSize && clean);
        if (leaveError is not null)
        {
            return leaveError;
        }

        var becameCanastra = meld.Cards.Length < BuracoRules.CanastraSize && ordered.Length >= BuracoRules.CanastraSize;
        RemoveFromHand(seat, cards);
        _melds[meldIndex] = new Meld(team, ordered, clean);
        seat.LastActionLabel = becameCanastra ? (clean ? "Canastra limpa!" : "Canastra suja!") : "Encaixou " + cards.Count;
        _dealerMessage = becameCanastra
            ? seat.DisplayName + " fechou uma canastra " + (clean ? "limpa!" : "suja!")
            : seat.DisplayName + " encaixou " + cards.Count + (cards.Count == 1 ? " carta." : " cartas.");
        AfterMeld(seat);
        return null;
    }

    private string? Discard(Seat seat, int index)
    {
        if (!_drewThisTurn)
        {
            return "Compre do monte ou pegue o lixo antes de descartar.";
        }

        if (index < 0 || index >= seat.Hand.Count)
        {
            return "Carta inválida.";
        }

        var team = TeamOf(seat.SeatIndex);
        if (seat.Hand.Count == 1 && !MortoAvailable(team) && !CanGoOut(team, false))
        {
            return "Você não pode ficar sem cartas: para bater o time precisa do morto e de uma canastra limpa.";
        }

        var card = seat.Hand[index];
        seat.Hand.RemoveAt(index);
        _discard.Add(card);
        seat.LastActionLabel = "Descartou " + BuracoRules.CardLabel(card);

        if (seat.Hand.Count == 0)
        {
            if (MortoAvailable(team))
            {
                TakeMorto(seat, team);
            }
            else
            {
                EndRound(seat, forfeitTeam: -1, "bateu descartando " + BuracoRules.CardLabel(card));
                return null;
            }
        }

        StartTurn(NextSeatFrom(seat.SeatIndex));
        return null;
    }

    /// <summary>
    /// A meld may leave the hand empty only when the team can take its morto or go out; otherwise at least two
    /// cards stay (one to discard, one to keep), so the seat can always finish the turn.
    /// </summary>
    private string? CheckHandLeft(Seat seat, int left, int team, bool makesCleanCanastra)
    {
        if (MortoAvailable(team) || CanGoOut(team, makesCleanCanastra))
        {
            return null;
        }

        return left >= 2 ? null : "Ainda não dá para bater: o time precisa do morto e de uma canastra limpa. Guarde cartas para descartar.";
    }

    private void AfterMeld(Seat seat)
    {
        if (seat.Hand.Count > 0)
        {
            return;
        }

        var team = TeamOf(seat.SeatIndex);
        if (MortoAvailable(team))
        {
            TakeMorto(seat, team); // keeps playing with the morto, then discards
            return;
        }

        EndRound(seat, forfeitTeam: -1, "bateu baixando tudo");
    }

    private bool MortoAvailable(int team) => !_tookMorto[team] && _mortos.Count > 0;

    private bool CanGoOut(int team, bool pendingCleanCanastra) =>
        (_tookMorto[team] || _mortos.Count == 0)
        && (pendingCleanCanastra || _melds.Any(meld => meld.Team == team && meld.IsCanastra && meld.Clean));

    private void TakeMorto(Seat seat, int team)
    {
        seat.Hand.AddRange(_mortos[^1]);
        _mortos.RemoveAt(_mortos.Count - 1);
        _tookMorto[team] = true;
        SortHand(seat);
        seat.LastActionLabel = "Pegou o morto";
        _dealerMessage = seat.DisplayName + " pegou o morto do " + TeamNames[team] + "!";
    }

    /// <summary>When the monte runs out, an untouched morto becomes the new monte.</summary>
    private bool RefillStockFromMorto()
    {
        if (_mortos.Count == 0)
        {
            return false;
        }

        _stock.AddRange(_mortos[^1]);
        _mortos.RemoveAt(_mortos.Count - 1);
        _dealerMessage = "Acabou o monte: um morto virou o novo monte.";
        return true;
    }

    private void StartTurn(int seatIndex)
    {
        _turnSeat = seatIndex;
        _drewThisTurn = false;
        _turnSecondsRemaining = TurnTimeLimitSeconds;
        _botThinkRemaining = BotThinkSeconds;
        if (seatIndex < 0)
        {
            return;
        }

        if (_stock.Count == 0 && _mortos.Count == 0)
        {
            EndRound(goOutSeat: null, forfeitTeam: -1, "acabou o monte");
            return;
        }

        _dealerMessage = _seats[seatIndex].DisplayName + ": compre do monte ou pegue o lixo.";
    }

    /// <summary>Scores the round, splits the pot between the winning team's players and opens the showdown.</summary>
    private void EndRound(Seat? goOutSeat, int forfeitTeam, string reason)
    {
        _phase = RoundPhase.Showdown;
        _turnSeat = -1;
        _drewThisTurn = false;
        _turnSecondsRemaining = 0;
        _showdownSecondsRemaining = ShowdownSeconds;

        for (var team = 0; team < 2; team++)
        {
            _finalScores[team] = TablePoints(team)
                - Participants().Where(seat => TeamOf(seat.SeatIndex) == team).Sum(seat => seat.Hand.Sum(BuracoRules.CardPoints))
                - (_tookMorto[team] ? 0 : BuracoRules.NoMortoPenalty)
                + (goOutSeat is not null && TeamOf(goOutSeat.SeatIndex) == team ? BuracoRules.GoOutBonus : 0);
        }

        var winningTeam = forfeitTeam >= 0 ? 1 - forfeitTeam
            : _finalScores[0] == _finalScores[1] ? -1
            : _finalScores[0] > _finalScores[1] ? 0 : 1;
        var winners = Participants().Where(seat => winningTeam < 0 || TeamOf(seat.SeatIndex) == winningTeam).ToArray();
        var share = winners.Length > 0 ? _potTotal / winners.Length : 0;
        var remainder = _potTotal - share * winners.Length;
        for (var i = 0; i < winners.Length; i++)
        {
            winners[i].Stack += share + (i == 0 ? remainder : 0);
            winners[i].IsWinner = winningTeam >= 0;
        }

        var scoreLine = "Time A " + _finalScores[0] + " × " + _finalScores[1] + " Time B";
        var who = goOutSeat is not null ? goOutSeat.DisplayName + " " + reason : char.ToUpperInvariant(reason[0]) + reason[1..];
        _winnerSummary = winningTeam < 0
            ? who + " · empate (" + scoreLine + "): cada um recebe sua parte."
            : who + " · " + TeamNames[winningTeam] + " venceu (" + scoreLine + ") e levou " + _potTotal + "!";
        _dealerMessage = _winnerSummary;
        _potTotal = 0;

        foreach (var seat in Participants())
        {
            var team = TeamOf(seat.SeatIndex);
            var delta = seat.Stack - seat.HandStartStack;
            seat.FinalHandDescription = TeamNames[team] + " · " + _finalScores[team] + " pts";
            _lastRoundStats.Add(new PokerRoundPlayerStat
            {
                SeatIndex = seat.SeatIndex,
                DisplayName = seat.DisplayName,
                IsBot = seat.IsBot,
                HasFolded = !seat.IsWinner,
                IsWinner = seat.IsWinner,
                IsReadyForNextRound = seat.IsBot,
                TotalBet = seat.TotalHandContribution,
                NetDelta = delta,
                FinalStack = seat.Stack,
                StatusLabel = delta > 0 ? "+" + delta : delta.ToString(),
                HandDescription = seat.FinalHandDescription,
                RevealedCards = seat.Hand.Take(12).ToArray()
            });
        }

        RecordWalletSettlements();
    }

    /// <summary>Melded card points plus canastra bonuses of a team.</summary>
    private int TablePoints(int team) =>
        _melds.Where(meld => meld.Team == team).Sum(meld => meld.Cards.Sum(BuracoRules.CardPoints)
            + (meld.IsCanastra ? (meld.Clean ? BuracoRules.CleanCanastraBonus : BuracoRules.DirtyCanastraBonus) : 0));

    private PokerCommandResult AdvanceShowdown(TableMemberState member)
    {
        if (_phase != RoundPhase.Showdown)
        {
            return Error("A rodada ainda não chegou ao fim.");
        }

        if (member.SeatIndex >= 0)
        {
            _seats[member.SeatIndex].IsReadyForNextRound = true;
        }

        if (AreAllHumansReadyForNextRound())
        {
            FinishShowdownAndPrepareNext();
        }

        return new PokerCommandResult(true);
    }

    private void FinishShowdownAndPrepareNext()
    {
        foreach (var seat in _seats.Where(seat => seat.Occupied && seat.Stack < Stake))
        {
            if (seat.IsBot)
            {
                seat.Stack = Math.Max(DefaultBuyIn, TableGameSupport.PracticeCoins);
                seat.LastActionLabel = "Bot recomprado";
                continue;
            }

            var owner = _members.Values.FirstOrDefault(member => member.SeatIndex == seat.SeatIndex);
            if (owner is not null)
            {
                owner.Wallet = TableGameSupport.SafeAdd(owner.Wallet, seat.Stack);
                owner.SeatIndex = -1;
                if (_allowBots && owner.Wallet < Stake)
                {
                    owner.Wallet = TableGameSupport.PracticeCoins;
                }
                _stakeVote.Withdraw(owner.UserId);
            }

            seat.Clear();
        }

        RecordWalletSettlements();
        ResetToWaiting("Preparando a próxima rodada de Buraco...");
        BeginRoundIfReady();
    }

    private bool RemoveBustedPracticeHumans()
    {
        if (!_allowBots)
        {
            return false;
        }

        var removed = false;
        foreach (var seat in _seats.Where(seat => seat.Occupied && !seat.IsBot && seat.Stack < Stake).ToArray())
        {
            var owner = _members.Values.FirstOrDefault(member => member.SeatIndex == seat.SeatIndex);
            if (owner is not null)
            {
                owner.Wallet = TableGameSupport.SafeAdd(owner.Wallet, seat.Stack);
                owner.SeatIndex = -1;
                if (owner.Wallet < Stake)
                {
                    owner.Wallet = TableGameSupport.PracticeCoins;
                }
                _stakeVote.Withdraw(owner.UserId);
            }

            seat.Clear();
            removed = true;
        }

        return removed;
    }

    private void ResetToWaiting(string message)
    {
        _phase = RoundPhase.WaitingForPlayers;
        _turnSeat = -1;
        _drewThisTurn = false;
        _potTotal = 0;
        _discard.Clear();
        _stock.Clear();
        _mortos.Clear();
        _melds.Clear();
        _lastRoundStats.Clear();
        _winnerSummary = string.Empty;
        foreach (var seat in _seats.Where(seat => seat.Occupied))
        {
            seat.Hand.Clear();
            seat.CurrentBet = 0;
            seat.TotalHandContribution = 0;
            seat.ParticipatedInCurrentHand = false;
            seat.IsWinner = false;
        }

        _turnSecondsRemaining = 0;
        _showdownSecondsRemaining = 0;
        _dealerMessage = message;
    }

    // ------------------------------------------------------------------ bots & timeouts

    /// <summary>
    /// Bot turn: takes the lixo when its top card fits a team meld or two hand cards, lays down every natural run
    /// it holds, extends the team melds (a wild only to close a canastra), then discards its least useful card.
    /// </summary>
    private void ExecuteBotTurn(Seat bot)
    {
        var team = TeamOf(bot.SeatIndex);
        if (!_drewThisTurn)
        {
            var top = _discard.Count > 0 ? _discard[^1] : null;
            if (top is null || !(FitsTeamMeld(team, top) || FormsRunWithHand(bot.Hand, top)) || TakeDiscardPile(bot) is not null)
            {
                Draw(bot);
            }

            if (_phase != RoundPhase.Playing || _turnSeat != bot.SeatIndex)
            {
                return;
            }
        }

        for (var guard = 0; guard < 30 && _phase == RoundPhase.Playing && _turnSeat == bot.SeatIndex; guard++)
        {
            if (!BotMeldOnce(bot, team))
            {
                break;
            }
        }

        if (_phase == RoundPhase.Playing && _turnSeat == bot.SeatIndex)
        {
            Discard(bot, LeastUsefulCard(bot.Hand));
        }
    }

    /// <summary>One meld action (extend first, then a new natural run, then a wild that closes a canastra).</summary>
    private bool BotMeldOnce(Seat bot, int team)
    {
        for (var m = 0; m < _melds.Count; m++)
        {
            if (_melds[m].Team != team)
            {
                continue;
            }

            for (var i = 0; i < bot.Hand.Count; i++)
            {
                if (bot.Hand[i].Rank != BuracoRules.WildRank && Extend(bot, m, [i]) is null)
                {
                    return true;
                }
            }
        }

        foreach (var run in NaturalRuns(bot.Hand))
        {
            if (LayDown(bot, run) is null)
            {
                return true;
            }
        }

        var wild = bot.Hand.FindIndex(card => card.Rank == BuracoRules.WildRank);
        if (wild >= 0)
        {
            for (var m = 0; m < _melds.Count; m++)
            {
                if (_melds[m].Team == team && _melds[m].Cards.Length == BuracoRules.CanastraSize - 1 && Extend(bot, m, [wild]) is null)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool FitsTeamMeld(int team, PokerCard card) =>
        card.Rank != BuracoRules.WildRank
        && _melds.Any(meld => meld.Team == team && BuracoRules.TryArrange(meld.Cards.Append(card).ToList(), out _, out _));

    private static bool FormsRunWithHand(List<PokerCard> hand, PokerCard card) =>
        card.Rank != BuracoRules.WildRank
        && NaturalRuns(hand.Append(card).ToList()).Any(run => run.Length >= 3);

    /// <summary>Longest natural runs (3+ cards, one suit, no wild) in a hand, as hand indices.</summary>
    private static IEnumerable<int[]> NaturalRuns(List<PokerCard> hand)
    {
        for (var suit = 0; suit < 4; suit++)
        {
            var byRank = new Dictionary<int, int>();
            for (var i = 0; i < hand.Count; i++)
            {
                if (hand[i].Suit == suit && hand[i].Rank != BuracoRules.WildRank)
                {
                    byRank.TryAdd(hand[i].Rank, i);
                }
            }

            var run = new List<int>();
            for (var rank = 3; rank <= BuracoRules.AceRank + 1; rank++)
            {
                if (rank <= BuracoRules.AceRank && byRank.TryGetValue(rank, out var index))
                {
                    run.Add(index);
                    continue;
                }

                if (run.Count >= 3)
                {
                    yield return run.ToArray();
                }

                run.Clear();
            }
        }
    }

    /// <summary>The card with the fewest neighbours of its suit in hand (never a wild unless only wilds are left).</summary>
    private static int LeastUsefulCard(List<PokerCard> hand)
    {
        var best = 0;
        var bestScore = int.MaxValue;
        for (var i = 0; i < hand.Count; i++)
        {
            var card = hand[i];
            var score = card.Rank == BuracoRules.WildRank
                ? 1000
                : hand.Count(other => !ReferenceEquals(other, card) && other.Suit == card.Suit && Math.Abs(other.Rank - card.Rank) is > 0 and <= 2) * 10
                  - BuracoRules.CardPoints(card) / 5;
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        return best;
    }

    /// <summary>Acts for an absent player: draws when needed, then discards its least useful card.</summary>
    private void AutoActOnTimeout(Seat seat, string label)
    {
        if (!_drewThisTurn)
        {
            Draw(seat);
        }

        if (_phase == RoundPhase.Playing && _turnSeat == seat.SeatIndex)
        {
            var team = TeamOf(seat.SeatIndex);
            if (seat.Hand.Count == 1 && !MortoAvailable(team) && !CanGoOut(team, false))
            {
                StartTurn(NextSeatFrom(seat.SeatIndex)); // cannot empty the hand: just pass
            }
            else
            {
                Discard(seat, LeastUsefulCard(seat.Hand));
            }
        }

        seat.LastActionLabel = label;
    }

    // ------------------------------------------------------------------ helpers

    private static PokerCommandResult Error(string message) => new(false, TableGameSupport.CreateDirectStatus(message));

    private static void SortHand(Seat seat) =>
        seat.Hand.Sort((a, b) => a.Suit != b.Suit ? a.Suit.CompareTo(b.Suit) : a.Rank.CompareTo(b.Rank));

    private static bool TryTakeIndices(Seat seat, int[] indices, out List<PokerCard> cards)
    {
        cards = [];
        if (indices.Length == 0 || indices.Distinct().Count() != indices.Length || indices.Any(index => index < 0 || index >= seat.Hand.Count))
        {
            return false;
        }

        cards = indices.Select(index => seat.Hand[index]).ToList();
        return true;
    }

    private static void RemoveFromHand(Seat seat, List<PokerCard> cards)
    {
        foreach (var card in cards)
        {
            seat.Hand.Remove(card);
        }
    }

    private PokerCard TakeFromStock()
    {
        var card = _stock[^1];
        _stock.RemoveAt(_stock.Count - 1);
        return card;
    }

    private IEnumerable<Seat> Participants() => _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand);

    /// <summary>Next participating seat clockwise (partners alternate with opponents around the table).</summary>
    private int NextSeatFrom(int fromSeat)
    {
        for (var offset = 1; offset <= MaxSeats; offset++)
        {
            var index = ((fromSeat < 0 ? -1 : fromSeat) + offset + MaxSeats) % MaxSeats;
            if (_seats[index].Occupied && (_seats[index].ParticipatedInCurrentHand || _phase == RoundPhase.WaitingForPlayers))
            {
                return index;
            }
        }

        return -1;
    }

    private bool AreAllHumansReadyForNextRound() =>
        _seats.Where(seat => seat.Occupied && !seat.IsBot).All(seat => seat.IsReadyForNextRound);

    private void RecordWalletSettlements() =>
        TableGameSupport.RecordWalletSettlements(_allowBots, _members.Values, seatIndex => _seats[seatIndex].Stack, _pendingWalletDeltas);

    private PokerServerMessage CreateSnapshotEvent(Guid userId)
    {
        var member = _members.GetValueOrDefault(userId);
        var localSeatIndex = member?.SeatIndex ?? -1;
        var localSeat = localSeatIndex >= 0 ? _seats[localSeatIndex] : null;
        var canAct = _phase == RoundPhase.Playing && localSeat is not null && _turnSeat == localSeatIndex;
        var showdown = _phase == RoundPhase.Showdown;

        var seatSnapshots = new PokerSeatSnapshot[MaxSeats];
        for (var i = 0; i < MaxSeats; i++)
        {
            var seat = _seats[i];
            var isLocal = i == localSeatIndex;
            seatSnapshots[i] = new PokerSeatSnapshot
            {
                SeatIndex = i,
                Occupied = seat.Occupied,
                IsBot = seat.IsBot,
                PlayerId = seat.PlayerId,
                DisplayName = seat.DisplayName,
                AvatarId = seat.AvatarId,
                VictoryAnimId = seat.VictoryAnimId,
                Stack = seat.Stack,
                CurrentBet = seat.CurrentBet,
                TotalHandContribution = seat.TotalHandContribution,
                IsDealer = i == _dealerSeat,
                IsActiveTurn = _phase == RoundPhase.Playing && _turnSeat == i,
                IsWinner = seat.IsWinner,
                WaitingForNextHand = seat.WaitingForNextHand,
                IsLocalPlayer = isLocal,
                IsDisconnected = seat.IsDisconnected,
                IsReadyForNextRound = seat.IsReadyForNextRound,
                DisconnectGraceRemaining = seat.DisconnectGraceRemaining,
                TurnSecondsRemaining = _turnSeat == i ? _turnSecondsRemaining : 0,
                HoleCardCount = seat.Hand.Count,
                LastActionLabel = seat.Occupied ? seat.LastActionLabel : string.Empty,
                RevealedCards = seat.Occupied && showdown && !isLocal ? seat.Hand.Take(12).ToArray() : []
            };
        }

        var seatedHumans = SeatedHumanIds();
        int[] liveScores = showdown ? _finalScores : [TablePoints(0), TablePoints(1)];
        var snapshot = new PokerRoomSnapshot
        {
            RoomId = _matchId.ToString("D"),
            GameCode = CardGameModeCatalog.Buraco.Code,
            GameKind = CardGameModeCatalog.Buraco.GameKind,
            HandId = _handId,
            ReplayEnabled = false,
            AllowBots = _allowBots,
            IsPersistentWallet = !_allowBots,
            MaxSeats = MaxSeats,
            SmallBlind = Stake,
            BigBlind = Stake,
            DefaultBuyIn = DefaultBuyIn,
            CenterBoardSlotCount = Math.Max(1, _discard.Count),
            PotTotal = _potTotal,
            CanCheck = canAct,
            LocalCardsRevealed = true,
            LocalPlayerReady = localSeat?.IsReadyForNextRound ?? false,
            LocalPlayerDisconnected = localSeat?.IsDisconnected ?? false,
            LocalDisconnectGraceRemaining = localSeat?.DisconnectGraceRemaining ?? 0,
            TurnSecondsRemaining = _turnSeat >= 0 ? _turnSecondsRemaining : 0,
            TurnTimeLimit = TurnTimeLimitSeconds,
            ShowdownSecondsRemaining = _showdownSecondsRemaining,
            StartCountdownSeconds = _startCountdown.Remaining,
            ReadyPlayersCount = _seats.Count(seat => seat.Occupied && !seat.IsBot && !seat.IsDisconnected && seat.IsReadyForNextRound),
            TotalPlayersCount = _seats.Count(seat => seat.Occupied && !seat.IsBot && !seat.IsDisconnected),
            SpectatorCount = _members.Values.Count(candidate => candidate.IsConnected && candidate.IsSpectator),
            LocalPlayerSeated = localSeatIndex >= 0,
            LocalSeatIndex = localSeatIndex,
            LocalWalletBalance = member?.Wallet ?? 0,
            Street = (int)_phase,
            DealerSeat = _dealerSeat,
            TurnSeat = _turnSeat,
            DealerMessage = _dealerMessage,
            WinnerSummary = _winnerSummary,
            DeckCommitmentHash = _deckCommitmentHash,
            Seats = seatSnapshots,
            RankedVote = _ranked.CreateSnapshot(userId, _allowBots, seatedHumans, BotsSeated()),
            RoundStats = showdown
                ? _lastRoundStats.Select(stat => new PokerRoundPlayerStat
                {
                    SeatIndex = stat.SeatIndex,
                    DisplayName = stat.DisplayName,
                    IsBot = stat.IsBot,
                    HasFolded = stat.HasFolded,
                    IsLocalPlayer = stat.SeatIndex == localSeatIndex,
                    IsWinner = stat.IsWinner,
                    IsReadyForNextRound = stat.SeatIndex >= 0 && stat.SeatIndex < MaxSeats && _seats[stat.SeatIndex].IsReadyForNextRound,
                    TotalBet = stat.TotalBet,
                    NetDelta = stat.NetDelta,
                    FinalStack = stat.FinalStack,
                    StatusLabel = stat.StatusLabel,
                    HandDescription = stat.HandDescription,
                    RevealedCards = stat.RevealedCards
                }).ToArray()
                : [],
            CommunityCards = _discard.ToArray(),
            CommunityCardSeats = Enumerable.Repeat(-1, _discard.Count).ToArray(),
            TeamAScore = liveScores[0],
            TeamBScore = liveScores[1],
            Scenery = Scenery,
            RoundStake = Stake,
            DrawPileCount = _stock.Count,
            LocalHasDrawn = canAct && _drewThisTurn,
            StakeOptions = StakeOptions,
            StakeVote = _stakeVote.CreateSnapshot(userId, localSeat is not null, seatedHumans.Length),
            Melds = _melds.Select(meld => new PokerMeldSnapshot
            {
                Team = meld.Team,
                Cards = meld.Cards,
                IsCanastra = meld.IsCanastra,
                IsClean = meld.Clean
            }).ToArray(),
            TeamTookMorto = [_tookMorto[0], _tookMorto[1]],
            MortosRemaining = _mortos.Count
        };

        return new PokerServerMessage
        {
            Type = "snapshot",
            Snapshot = snapshot,
            PrivateHoleCards = localSeat is not null && !localSeat.WaitingForNextHand ? localSeat.Hand.ToArray() : []
        };
    }

    private enum RoundPhase
    {
        WaitingForPlayers = 0,
        Shuffling = 1,
        Playing = 2,
        Showdown = 6
    }

    private sealed record Meld(int Team, PokerCard[] Cards, bool Clean)
    {
        public bool IsCanastra => Cards.Length >= BuracoRules.CanastraSize;
    }

    private sealed class Seat(int seatIndex)
    {
        public int SeatIndex { get; } = seatIndex;
        public bool Occupied { get; set; }
        public bool IsBot { get; set; }
        public string PlayerId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string AvatarId { get; set; } = string.Empty;
        public string VictoryAnimId { get; set; } = string.Empty;
        public long Stack { get; set; }
        public long HandStartStack { get; set; }
        public long CurrentBet { get; set; }
        public long TotalHandContribution { get; set; }
        public bool ParticipatedInCurrentHand { get; set; }
        public bool WaitingForNextHand { get; set; }
        public bool IsWinner { get; set; }
        public bool IsDisconnected { get; set; }
        public bool IsReadyForNextRound { get; set; }
        public float DisconnectGraceRemaining { get; set; }
        public string FinalHandDescription { get; set; } = string.Empty;
        public string LastActionLabel { get; set; } = string.Empty;
        public List<PokerCard> Hand { get; } = new(32);

        public void ResetForOccupant(bool isBot, string playerId, string displayName, string avatarId, string victoryAnimId, long stack, bool waitingForNextHand)
        {
            Clear();
            Occupied = true;
            IsBot = isBot;
            PlayerId = playerId;
            DisplayName = displayName;
            AvatarId = avatarId;
            VictoryAnimId = victoryAnimId;
            Stack = stack;
            HandStartStack = stack;
            WaitingForNextHand = waitingForNextHand;
            IsReadyForNextRound = isBot;
            LastActionLabel = waitingForNextHand ? "Aguardando rodada" : "Pronto";
        }

        public void PrepareHand(bool waiting)
        {
            WaitingForNextHand = waiting;
            ParticipatedInCurrentHand = !waiting;
            IsWinner = false;
            IsReadyForNextRound = IsBot;
            HandStartStack = Stack;
            CurrentBet = 0;
            TotalHandContribution = 0;
            FinalHandDescription = string.Empty;
            LastActionLabel = waiting ? "Sem saldo" : string.Empty;
            Hand.Clear();
        }

        public void Clear()
        {
            Occupied = false;
            IsBot = false;
            PlayerId = string.Empty;
            DisplayName = string.Empty;
            AvatarId = string.Empty;
            VictoryAnimId = string.Empty;
            Stack = 0;
            HandStartStack = 0;
            CurrentBet = 0;
            TotalHandContribution = 0;
            ParticipatedInCurrentHand = false;
            WaitingForNextHand = false;
            IsWinner = false;
            IsDisconnected = false;
            IsReadyForNextRound = false;
            DisconnectGraceRemaining = 0;
            FinalHandDescription = string.Empty;
            LastActionLabel = string.Empty;
            Hand.Clear();
        }
    }
}
