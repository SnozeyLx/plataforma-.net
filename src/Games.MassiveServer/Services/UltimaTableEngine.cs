namespace Games.MassiveServer.Services;

/// <summary>
/// Authoritative "ÚLTIMA!" table engine (Poker Party's colour-matching shedding game, 2–6 players).
/// <para>
/// Cards reuse <see cref="PokerCard"/>: <c>Suit</c> is the colour (0 vermelho, 1 amarelo, 2 verde, 3 azul, 4 = coringa)
/// and <c>Rank</c> the face (0–9 numbers, 10 bloqueio, 11 inverte, 12 +2, 13 troca-cor, 14 +4).
/// </para>
/// <para>
/// Every round each player puts the table's <see cref="RoundStake"/> in the pot and whoever empties the hand first
/// takes it. The stake comes from the room and only changes when every seated player votes for the same value.
/// </para>
/// Commands: <c>action</c> with ActionType 0 = comprar / passar, 1–3 = jogar carta
/// (TargetAmount = card index + chosen colour × 1000 + 10000 when "ÚLTIMA!" was called), <c>stakevote</c> (TargetAmount).
/// </summary>
public sealed class UltimaTableEngine : ITableGameEngine, IRoundStakeTable
{
    public const int MaxSeats = 6;
    public const int ColorCount = 4;
    public const int WildSuit = 4;
    public const int RankSkip = 10;
    public const int RankReverse = 11;
    public const int RankDrawTwo = 12;
    public const int RankWild = 13;
    public const int RankWildDrawFour = 14;
    public const int StartingHandSize = 7;
    public const long DefaultStake = 20;
    public const int ColorMultiplier = 1000;
    public const int CalledLastCardFlag = 10000;

    /// <summary>Stakes offered when creating a room or voting a change (coins per player per round).</summary>
    public static readonly long[] StakeOptions = [10, 20, 50, 100, 200, 500];

    private const float TurnTimeLimitSeconds = 20f;
    private const float DisconnectGraceSeconds = 30f;
    private const float ShufflePhaseSeconds = 1.2f;
    private const float BotThinkSeconds = 0.9f;
    private const float ShowdownSeconds = 20f;
    private const int BuyInRounds = 15;
    private const int ForgotLastCardPenalty = 2;
    private const int DeckSize = 108;
    private static readonly string[] ColorNames = ["Vermelho", "Amarelo", "Verde", "Azul"];

    private readonly Guid _matchId;
    private bool _allowBots;
    private readonly RankedTableSwitch _ranked = new();
    private readonly Seat[] _seats = Enumerable.Range(0, MaxSeats).Select(index => new Seat(index)).ToArray();
    private readonly Dictionary<Guid, TableMemberState> _members = [];
    private readonly List<PokerCard> _drawPile = new(DeckSize);
    private readonly List<PokerCard> _discard = new(DeckSize);
    private readonly List<PokerRoundPlayerStat> _lastRoundStats = [];
    private readonly Dictionary<Guid, long> _pendingWalletDeltas = [];
    private readonly RoundStakeVote _stakeVote;
    private readonly Random _random = new();

    private int _handCounter;
    private readonly BotOnlyRounds _botRounds = new();
    private int _botCounter;
    private int _dealerSeat = -1;
    private int _turnSeat = -1;
    private int _direction = 1;
    private int _activeColor = -1;
    private int _drawnCardIndex = -1;
    private long _potTotal;
    private float _phaseTimer;
    private float _turnSecondsRemaining;
    private float _showdownSecondsRemaining;
    private float _botThinkRemaining;
    private string _handId = string.Empty;
    private string _serverSalt = string.Empty;
    private string _deckCommitmentHash = string.Empty;
    private string _dealerMessage = "Aguardando jogadores para a primeira rodada de ÚLTIMA!...";
    private readonly TableStartCountdown _startCountdown = new();
    private string _winnerSummary = string.Empty;
    private RoundPhase _phase = RoundPhase.WaitingForPlayers;

    public UltimaTableEngine(Guid matchId, bool allowBots, long roundStake = DefaultStake)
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

    /// <summary>Coins every player puts in the pot each round.</summary>
    public long RoundStake => _stakeVote.Stake;

    public string Scenery { get; set; } = RoomSceneries.Default;

    public static bool IsValidStake(long stake) => Array.IndexOf(StakeOptions, stake) >= 0;

    public static long NormalizeStake(long stake) => IsValidStake(stake) ? stake : DefaultStake;

    public static bool IsWild(PokerCard card) => card.Suit == WildSuit;

    /// <summary>Whether <paramref name="card"/> may go on <paramref name="top"/> when the colour in play is <paramref name="activeColor"/>.</summary>
    public static bool CanPlayOn(PokerCard card, PokerCard top, int activeColor) =>
        IsWild(card) || card.Suit == activeColor || card.Rank == top.Rank;

    /// <summary>The 108-card deck: per colour one 0, two of 1–9, two of each action; four troca-cor and four +4.</summary>
    public static List<PokerCard> CreateDeck()
    {
        var deck = new List<PokerCard>(DeckSize);
        for (var color = 0; color < ColorCount; color++)
        {
            Add(deck, color, 0);
            for (var rank = 1; rank <= RankDrawTwo; rank++)
            {
                Add(deck, color, rank);
                Add(deck, color, rank);
            }
        }

        for (var i = 0; i < 4; i++)
        {
            Add(deck, WildSuit, RankWild);
            Add(deck, WildSuit, RankWildDrawFour);
        }

        return deck;

        static void Add(List<PokerCard> list, int suit, int rank) =>
            list.Add(new PokerCard { Suit = suit, Rank = rank, DeckIndex = list.Count });
    }

    public static string CardLabel(PokerCard card) => card.Rank switch
    {
        RankWild => "Troca-cor",
        RankWildDrawFour => "+4",
        RankSkip => "Bloqueio " + ColorName(card.Suit),
        RankReverse => "Inverte " + ColorName(card.Suit),
        RankDrawTwo => "+2 " + ColorName(card.Suit),
        _ => card.Rank + " " + ColorName(card.Suit)
    };

    public static string ColorName(int color) => color >= 0 && color < ColorCount ? ColorNames[color] : string.Empty;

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
        _members.Values
            .Where(member => member.SeatIndex >= 0 && !member.IsSpectator)
            .Select(member => member.UserId)
            .ToArray();

    private bool BotsSeated() => _seats.Any(seat => seat.Occupied && seat.IsBot);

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

        if (!(_phase is RoundPhase.WaitingForPlayers or RoundPhase.Showdown) || _ranked.Balances is not { } balances)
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

    private long DefaultBuyIn => _stakeVote.Stake * BuyInRounds;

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

        switch (command.Type.ToLowerInvariant())
        {
            case "sit":
                return Sit(member, command);
            case "stand":
                return Stand(member);
            case "action":
                return ApplyPlayerAction(member, command);
            case "addbot":
                return AddBot();
            case "removebot":
                return RemoveBot(command.SeatIndex);
            case "advanceshowdown":
                return AdvanceShowdown(member);
            case "rankedvote":
                return ToggleRankedVote(member);
            case "stakevote":
                return VoteStake(member, command.TargetAmount);
            case "replay":
                return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Replay indisponível no ÚLTIMA!."));
            case "toggle-reveal":
                return new PokerCommandResult(false);
            default:
                return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Comando desconhecido."));
        }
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
        foreach (var seat in _seats)
        {
            if (!seat.Occupied || seat.IsBot || !seat.IsDisconnected)
            {
                continue;
            }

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
                if (_phaseTimer <= 0f)
                {
                    DealAfterShuffle();
                    return true;
                }

                return changed;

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
                var playable = CanStart(out var waiting);
                return _startCountdown.Advance(playable, TableStartCountdown.RosterOf(_seats.Select(seat => seat.Occupied)),
                    deltaSeconds, waiting, ref _dealerMessage, BeginRoundIfReady) | changed;

            default:
                return changed;
        }

        var activeSeat = _turnSeat >= 0 ? _seats[_turnSeat] : null;
        if (activeSeat is null || !activeSeat.Occupied || !activeSeat.ParticipatedInCurrentHand)
        {
            return changed;
        }

        _turnSecondsRemaining = Math.Max(0f, _turnSecondsRemaining - deltaSeconds);
        if (_turnSecondsRemaining <= 0f)
        {
            AutoActOnTimeout(activeSeat, "Tempo esgotado");
            return true;
        }

        if (activeSeat.IsBot)
        {
            _botThinkRemaining = Math.Max(0f, _botThinkRemaining - deltaSeconds);
            if (_botThinkRemaining <= 0f)
            {
                try
                {
                    ExecuteBotTurn(activeSeat);
                }
                catch (Exception)
                {
                    // The bot logic failed: just draw/pass so the table never stalls on it.
                    DrawOrPass(activeSeat);
                    if (_turnSeat == activeSeat.SeatIndex) DrawOrPass(activeSeat);
                }

                return true;
            }
        }

        return changed;
    }

    // ------------------------------------------------------------------ seats

    private PokerCommandResult Sit(TableMemberState member, PokerClientCommand command)
    {
        if (_ranked.Requested)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("A mesa está passando a valer moedas. Sente-se quando a próxima rodada começar."));
        }

        if (member.SeatIndex >= 0)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Você já está sentado na mesa."));
        }

        var seatIndex = command.SeatIndex;
        if (seatIndex < 0 || seatIndex >= MaxSeats || _seats[seatIndex].Occupied)
        {
            seatIndex = command.SeatIndex >= 0 && command.SeatIndex < MaxSeats && _seats[command.SeatIndex].Occupied
                ? -1
                : Array.FindIndex(_seats, seat => !seat.Occupied);
        }

        if (seatIndex < 0)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus(
                command.SeatIndex >= 0 && command.SeatIndex < MaxSeats ? "Este assento já está ocupado." : "Todos os assentos estão ocupados."));
        }

        if (member.Wallet < _stakeVote.Stake)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Saldo insuficiente: a rodada vale " + _stakeVote.Stake + " moedas."));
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

    private PokerCommandResult Stand(TableMemberState member)
    {
        if (member.SeatIndex < 0)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Você não está sentado."));
        }

        var seat = _seats[member.SeatIndex];
        member.Wallet = TableGameSupport.SafeAdd(member.Wallet, seat.Stack);
        member.SeatIndex = -1;
        if (_allowBots && member.Wallet < _stakeVote.Stake)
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
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Bots desativados nesta sala."));
        }

        if (_ranked.Requested)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Todos votaram para valer moedas. Bots não podem entrar."));
        }

        var seatIndex = Array.FindIndex(_seats, seat => !seat.Occupied);
        if (seatIndex < 0)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Todos os assentos estão ocupados."));
        }

        _botCounter++;
        _seats[seatIndex].ResetForOccupant(
            isBot: true,
            playerId: "bot-" + _botCounter,
            displayName: "Bot Última #" + _botCounter,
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
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Bots desativados nesta sala."));
        }

        var seat = requestedSeatIndex >= 0 && requestedSeatIndex < MaxSeats && _seats[requestedSeatIndex].IsBot
            ? _seats[requestedSeatIndex]
            : _seats.FirstOrDefault(candidate => candidate.Occupied && candidate.IsBot);
        if (seat is null)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Nenhum bot sentado."));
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

    /// <summary>Empties a seat and keeps the round playable: its cards go under the draw pile, the turn moves on.</summary>
    private void RemoveSeat(Seat seat, string reason)
    {
        var wasPlaying = _phase == RoundPhase.Playing && seat.ParticipatedInCurrentHand;
        var hadTurn = wasPlaying && _turnSeat == seat.SeatIndex;
        var nextSeat = hadTurn ? NextSeatFrom(seat.SeatIndex, 1) : -1;
        if (wasPlaying)
        {
            _drawPile.InsertRange(0, seat.HoleCards);
        }

        seat.Clear();
        if (!wasPlaying)
        {
            if (_phase != RoundPhase.Showdown && CountOccupiedSeats() < 2)
            {
                ResetToWaiting("Aguardando jogadores para a próxima rodada de ÚLTIMA!...");
            }

            return;
        }

        var remaining = _seats.Where(candidate => candidate.Occupied && candidate.ParticipatedInCurrentHand).ToArray();
        if (remaining.Length == 1)
        {
            ResolveRoundWin(remaining[0], "Último jogador na mesa (" + reason.ToLowerInvariant() + ")");
            return;
        }

        if (remaining.Length == 0)
        {
            ResetToWaiting("Aguardando jogadores para a próxima rodada de ÚLTIMA!...");
            return;
        }

        if (hadTurn)
        {
            StartTurn(nextSeat);
        }
    }

    // ------------------------------------------------------------------ stake vote

    private PokerCommandResult VoteStake(TableMemberState member, long proposed)
    {
        if (member.SeatIndex < 0)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Sente-se para votar no valor da rodada."));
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

    /// <summary>Applies the voted stake between rounds once every seated player agreed.</summary>
    private bool SyncStakeVote()
    {
        var changed = _stakeVote.Sync(SeatedHumanIds(), _phase is RoundPhase.WaitingForPlayers or RoundPhase.Showdown, out var announcement);
        if (announcement is not null)
        {
            _dealerMessage = announcement;
        }

        return changed;
    }

    // ------------------------------------------------------------------ round flow

    /// <summary>Two or more seated players able to pay the round's stake.</summary>
    private bool CanStart(out string waitingMessage)
    {
        var ready = _seats.Count(seat => seat.Occupied && seat.Stack >= _stakeVote.Stake);
        waitingMessage = ready >= 2
            ? string.Empty
            : CountOccupiedSeats() < 2
                ? "Aguardando mais um jogador para começar o ÚLTIMA!..."
                : "Falta saldo para a rodada de " + _stakeVote.Stake + ".";
        return ready >= 2;
    }

    private void BeginRoundIfReady()
    {
        if (_phase != RoundPhase.WaitingForPlayers)
        {
            return;
        }

        SyncStakeVote();
        if (!CanStart(out var waiting))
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
        _handId = "ultima-" + _handCounter.ToString("D4");
        _lastRoundStats.Clear();
        _discard.Clear();
        _drawPile.Clear();
        _potTotal = 0;
        _direction = 1;
        _activeColor = -1;
        _drawnCardIndex = -1;
        _winnerSummary = string.Empty;

        foreach (var seat in _seats.Where(seat => seat.Occupied))
        {
            seat.PrepareHand(waiting: seat.Stack < _stakeVote.Stake);
        }

        _dealerSeat = NextOccupiedParticipant(_dealerSeat);
        _drawPile.AddRange(CreateDeck());
        TableGameSupport.ShuffleWithCommitment(_drawPile, out _serverSalt, out _deckCommitmentHash);
        _phase = RoundPhase.Shuffling;
        _phaseTimer = ShufflePhaseSeconds;
        _dealerMessage = "Embaralhando as 108 cartas do ÚLTIMA!...";
    }

    private void DealAfterShuffle()
    {
        foreach (var seat in Participants())
        {
            var ante = Math.Min(seat.Stack, _stakeVote.Stake);
            seat.Stack -= ante;
            seat.TotalHandContribution = ante;
            seat.CurrentBet = ante;
            _potTotal += ante;
            seat.LastActionLabel = "Entrou com " + ante;
        }

        for (var round = 0; round < StartingHandSize; round++)
        {
            foreach (var seat in Participants())
            {
                seat.HoleCards.Add(TakeFromPile());
            }
        }

        // The first card of the discard pile is always a number: action and wild cards go back under the pile.
        var first = TakeFromPile();
        while (first.Rank > 9)
        {
            _drawPile.Insert(0, first);
            first = TakeFromPile();
        }

        _discard.Add(first);
        _activeColor = first.Suit;
        _phase = RoundPhase.Playing;
        StartTurn(NextSeatFrom(_dealerSeat, 1));
    }

    private PokerCommandResult ApplyPlayerAction(TableMemberState member, PokerClientCommand command)
    {
        if (_phase != RoundPhase.Playing)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Aguarde o início da rodada."));
        }

        if (member.SeatIndex < 0 || member.SeatIndex != _turnSeat)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Ainda não é a sua vez."));
        }

        if (command.SequenceNumber <= member.LastActionSequence)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Ação duplicada ou expirada."));
        }

        member.LastActionSequence = command.SequenceNumber;
        var seat = _seats[member.SeatIndex];
        if (command.ActionType == 0)
        {
            DrawOrPass(seat);
            return new PokerCommandResult(true);
        }

        if (command.ActionType is < 1 or > 3)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Ação inválida no ÚLTIMA!."));
        }

        var encoded = Math.Max(0, command.TargetAmount);
        var called = encoded >= CalledLastCardFlag;
        encoded %= CalledLastCardFlag;
        var cardIndex = (int)(encoded % ColorMultiplier);
        var chosenColor = (int)(encoded / ColorMultiplier);
        var error = PlayCard(seat, cardIndex, chosenColor, called);
        return error is null
            ? new PokerCommandResult(true)
            : new PokerCommandResult(false, TableGameSupport.CreateDirectStatus(error));
    }

    /// <summary>Plays a card; returns an error message (nothing changes) when the move is not allowed.</summary>
    private string? PlayCard(Seat seat, int cardIndex, int chosenColor, bool calledLastCard)
    {
        if (cardIndex < 0 || cardIndex >= seat.HoleCards.Count)
        {
            return "Carta inválida.";
        }

        if (_drawnCardIndex >= 0 && cardIndex != _drawnCardIndex)
        {
            return "Depois de comprar, só dá para jogar a carta comprada (ou passar).";
        }

        var card = seat.HoleCards[cardIndex];
        if (!CanPlayOn(card, TopCard, _activeColor))
        {
            return "Essa carta não combina com a cor " + ColorName(_activeColor) + " nem com o valor da mesa.";
        }

        seat.HoleCards.RemoveAt(cardIndex);
        _discard.Add(card);
        _drawnCardIndex = -1;
        _activeColor = IsWild(card)
            ? (chosenColor >= 0 && chosenColor < ColorCount ? chosenColor : FavouriteColor(seat))
            : card.Suit;
        seat.LastActionLabel = IsWild(card) ? CardLabel(card) + " → " + ColorName(_activeColor) : CardLabel(card);

        if (seat.HoleCards.Count == 0)
        {
            ResolveRoundWin(seat, "bateu com " + CardLabel(card));
            return null;
        }

        if (seat.HoleCards.Count == 1)
        {
            if (calledLastCard)
            {
                seat.LastActionLabel = "ÚLTIMA!";
                _dealerMessage = seat.DisplayName + " gritou ÚLTIMA!";
            }
            else
            {
                DrawCards(seat, ForgotLastCardPenalty);
                seat.LastActionLabel = "Esqueceu o ÚLTIMA! +" + ForgotLastCardPenalty;
            }
        }

        var participants = Participants().Count();
        switch (card.Rank)
        {
            case RankSkip:
                StartTurn(NextSeatFrom(seat.SeatIndex, 2));
                break;
            case RankReverse:
                _direction = -_direction;
                StartTurn(NextSeatFrom(seat.SeatIndex, participants == 2 ? 2 : 1));
                break;
            case RankDrawTwo:
            case RankWildDrawFour:
                var victim = NextSeatFrom(seat.SeatIndex, 1);
                var amount = card.Rank == RankDrawTwo ? 2 : 4;
                if (victim >= 0)
                {
                    DrawCards(_seats[victim], amount);
                    _seats[victim].LastActionLabel = "Comprou " + amount + " e perdeu a vez";
                }

                StartTurn(NextSeatFrom(seat.SeatIndex, 2));
                break;
            default:
                StartTurn(NextSeatFrom(seat.SeatIndex, 1));
                break;
        }

        return null;
    }

    /// <summary>First press draws one card (keeping the turn when it can be played); a second press passes.</summary>
    private void DrawOrPass(Seat seat)
    {
        if (_drawnCardIndex >= 0)
        {
            seat.LastActionLabel = "Passou";
            StartTurn(NextSeatFrom(seat.SeatIndex, 1));
            return;
        }

        var drawn = DrawCards(seat, 1);
        if (drawn == 0)
        {
            seat.LastActionLabel = "Sem cartas para comprar · passou";
            StartTurn(NextSeatFrom(seat.SeatIndex, 1));
            return;
        }

        var newIndex = seat.HoleCards.Count - 1;
        if (CanPlayOn(seat.HoleCards[newIndex], TopCard, _activeColor))
        {
            _drawnCardIndex = newIndex;
            seat.LastActionLabel = "Comprou 1";
            _turnSecondsRemaining = Math.Max(_turnSecondsRemaining, 8f);
            _botThinkRemaining = BotThinkSeconds;
            _dealerMessage = seat.DisplayName + " comprou uma carta que serve: jogar ou passar?";
            return;
        }

        seat.LastActionLabel = "Comprou 1 e passou";
        StartTurn(NextSeatFrom(seat.SeatIndex, 1));
    }

    private int DrawCards(Seat seat, int count)
    {
        var drawn = 0;
        for (var i = 0; i < count; i++)
        {
            if (_drawPile.Count == 0)
            {
                RecycleDiscardPile();
            }

            if (_drawPile.Count == 0)
            {
                break;
            }

            seat.HoleCards.Add(TakeFromPile());
            drawn++;
        }

        return drawn;
    }

    /// <summary>When the draw pile runs out, everything under the top card is shuffled back in.</summary>
    private void RecycleDiscardPile()
    {
        if (_discard.Count <= 1)
        {
            return;
        }

        var top = _discard[^1];
        _drawPile.AddRange(_discard.Take(_discard.Count - 1));
        _discard.Clear();
        _discard.Add(top);
        for (var i = _drawPile.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (_drawPile[i], _drawPile[j]) = (_drawPile[j], _drawPile[i]);
        }
    }

    private PokerCard TakeFromPile()
    {
        var card = _drawPile[^1];
        _drawPile.RemoveAt(_drawPile.Count - 1);
        return card;
    }

    private PokerCard TopCard => _discard.Count > 0 ? _discard[^1] : new PokerCard { Suit = _activeColor, Rank = -1 };

    private void StartTurn(int seatIndex)
    {
        _turnSeat = seatIndex;
        _drawnCardIndex = -1;
        _turnSecondsRemaining = TurnTimeLimitSeconds;
        _botThinkRemaining = BotThinkSeconds;
        if (seatIndex < 0)
        {
            return;
        }

        var seat = _seats[seatIndex];
        _dealerMessage = seat.DisplayName + " · cor " + ColorName(_activeColor) + (_direction > 0 ? " · sentido horário" : " · sentido anti-horário");
    }

    private void ResolveRoundWin(Seat winner, string reason)
    {
        _phase = RoundPhase.Showdown;
        _turnSeat = -1;
        _drawnCardIndex = -1;
        _turnSecondsRemaining = 0;
        _showdownSecondsRemaining = ShowdownSeconds;

        winner.Stack += _potTotal;
        winner.IsWinner = true;
        _winnerSummary = winner.DisplayName + " " + reason + " e levou " + _potTotal + "!";
        _dealerMessage = _winnerSummary;
        _potTotal = 0;

        foreach (var seat in Participants())
        {
            var won = seat == winner;
            var delta = seat.Stack - seat.HandStartStack;
            seat.FinalHandDescription = won ? "Bateu!" : seat.HoleCards.Count + (seat.HoleCards.Count == 1 ? " carta na mão" : " cartas na mão");
            _lastRoundStats.Add(new PokerRoundPlayerStat
            {
                SeatIndex = seat.SeatIndex,
                DisplayName = seat.DisplayName,
                IsBot = seat.IsBot,
                HasFolded = !won,
                IsWinner = won,
                IsReadyForNextRound = seat.IsBot,
                TotalBet = seat.TotalHandContribution,
                NetDelta = delta,
                FinalStack = seat.Stack,
                StatusLabel = won ? "+" + delta : delta.ToString(),
                HandDescription = seat.FinalHandDescription,
                RevealedCards = seat.HoleCards.Take(12).ToArray()
            });
        }

        RecordWalletSettlements();
    }

    private PokerCommandResult AdvanceShowdown(TableMemberState member)
    {
        if (_phase != RoundPhase.Showdown)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("A rodada ainda não chegou ao fim."));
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
        foreach (var seat in _seats.Where(seat => seat.Occupied && seat.Stack < _stakeVote.Stake))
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
                if (_allowBots && owner.Wallet < _stakeVote.Stake)
                {
                    owner.Wallet = TableGameSupport.PracticeCoins;
                }
                _stakeVote.Withdraw(owner.UserId);
            }

            seat.Clear();
        }

        RecordWalletSettlements();
        ResetToWaiting("Preparando a próxima rodada de ÚLTIMA!...");
        BeginRoundIfReady();
    }

    private bool RemoveBustedPracticeHumans()
    {
        if (!_allowBots)
        {
            return false;
        }

        var removed = false;
        foreach (var seat in _seats.Where(seat => seat.Occupied && !seat.IsBot && seat.Stack < _stakeVote.Stake).ToArray())
        {
            var owner = _members.Values.FirstOrDefault(member => member.SeatIndex == seat.SeatIndex);
            if (owner is not null)
            {
                owner.Wallet = TableGameSupport.SafeAdd(owner.Wallet, seat.Stack);
                owner.SeatIndex = -1;
                if (owner.Wallet < _stakeVote.Stake)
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
        _drawnCardIndex = -1;
        _potTotal = 0;
        _discard.Clear();
        _drawPile.Clear();
        _lastRoundStats.Clear();
        _winnerSummary = string.Empty;
        _activeColor = -1;
        foreach (var seat in _seats.Where(seat => seat.Occupied))
        {
            seat.HoleCards.Clear();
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

    private void ExecuteBotTurn(Seat bot) => PlayBestOrDraw(bot, mayCallLastCard: true);

    /// <summary>Plays the best card the seat holds (the drawn one only, after a draw) or draws/passes when none fits.</summary>
    private void PlayBestOrDraw(Seat bot, bool mayCallLastCard)
    {
        var top = TopCard;
        var candidates = Enumerable.Range(0, bot.HoleCards.Count)
            .Where(index => (_drawnCardIndex < 0 || index == _drawnCardIndex) && CanPlayOn(bot.HoleCards[index], top, _activeColor))
            .ToArray();
        if (candidates.Length == 0)
        {
            DrawOrPass(bot);
            return;
        }

        // Prefer matching cards, attack with actions when an opponent is about to win, keep wild cards for last.
        var nextSeat = NextSeatFrom(bot.SeatIndex, 1);
        var threat = nextSeat >= 0 && _seats[nextSeat].HoleCards.Count <= 2;
        var chosen = candidates
            .OrderBy(index => IsWild(bot.HoleCards[index]) ? 2 : 0)
            .ThenByDescending(index => threat && bot.HoleCards[index].Rank >= RankSkip ? 1 : 0)
            .ThenByDescending(index => bot.HoleCards[index].Rank)
            .First();
        var callsLastCard = mayCallLastCard && bot.HoleCards.Count == 2 && _random.NextDouble() < 0.85;
        PlayCard(bot, chosen, FavouriteColor(bot, chosen), callsLastCard);
    }

    /// <summary>
    /// Acts for an absent player: plays a card that fits (never calling ÚLTIMA! for them), otherwise draws and
    /// plays the drawn card when it fits, else passes. Only drawing would let an AFK seat hoard the deck until
    /// nobody can play and the table stalls forever.
    /// </summary>
    private void AutoActOnTimeout(Seat seat, string label)
    {
        PlayBestOrDraw(seat, mayCallLastCard: false);
        if (_turnSeat == seat.SeatIndex && _phase == RoundPhase.Playing)
        {
            PlayBestOrDraw(seat, mayCallLastCard: false); // the drawn card fits: play it
        }

        seat.LastActionLabel = label;
    }

    /// <summary>The colour the seat holds most of (ignoring the card about to be played).</summary>
    private int FavouriteColor(Seat seat, int ignoreIndex = -1)
    {
        var counts = new int[ColorCount];
        for (var i = 0; i < seat.HoleCards.Count; i++)
        {
            var card = seat.HoleCards[i];
            if (i != ignoreIndex && card.Suit < ColorCount)
            {
                counts[card.Suit]++;
            }
        }

        var best = 0;
        for (var color = 1; color < ColorCount; color++)
        {
            if (counts[color] > counts[best])
            {
                best = color;
            }
        }

        return best;
    }

    // ------------------------------------------------------------------ helpers

    private IEnumerable<Seat> Participants() => _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand);

    /// <summary>Walks <paramref name="steps"/> participating seats from <paramref name="fromSeat"/> in the current direction.</summary>
    private int NextSeatFrom(int fromSeat, int steps)
    {
        var index = fromSeat < 0 ? 0 : fromSeat;
        var found = -1;
        for (var step = 0; step < steps; step++)
        {
            found = -1;
            for (var offset = 1; offset <= MaxSeats; offset++)
            {
                var candidate = ((index + offset * _direction) % MaxSeats + MaxSeats) % MaxSeats;
                if (_seats[candidate].Occupied && _seats[candidate].ParticipatedInCurrentHand)
                {
                    found = candidate;
                    break;
                }
            }

            if (found < 0)
            {
                return -1;
            }

            index = found;
        }

        return found;
    }

    private int NextOccupiedParticipant(int afterSeat)
    {
        for (var offset = 1; offset <= MaxSeats; offset++)
        {
            var index = ((afterSeat < 0 ? -1 : afterSeat) + offset) % MaxSeats;
            if (_seats[index].Occupied && _seats[index].ParticipatedInCurrentHand)
            {
                return index;
            }
        }

        return -1;
    }

    private bool AreAllHumansReadyForNextRound() =>
        _seats.Where(seat => seat.Occupied && !seat.IsBot).All(seat => seat.IsReadyForNextRound);

    private int CountOccupiedSeats() => _seats.Count(seat => seat.Occupied);

    private void RecordWalletSettlements() =>
        TableGameSupport.RecordWalletSettlements(_allowBots, _members.Values, seatIndex => _seats[seatIndex].Stack, _pendingWalletDeltas);

    private int[] PlayableIndices(Seat seat)
    {
        if (_phase != RoundPhase.Playing || _turnSeat != seat.SeatIndex)
        {
            return [];
        }

        var top = TopCard;
        return Enumerable.Range(0, seat.HoleCards.Count)
            .Where(index => (_drawnCardIndex < 0 || index == _drawnCardIndex) && CanPlayOn(seat.HoleCards[index], top, _activeColor))
            .ToArray();
    }

    private PokerServerMessage CreateSnapshotEvent(Guid userId)
    {
        var member = _members.GetValueOrDefault(userId);
        var localSeatIndex = member?.SeatIndex ?? -1;
        var localSeat = localSeatIndex >= 0 ? _seats[localSeatIndex] : null;
        var canAct = _phase == RoundPhase.Playing && localSeat is not null && _turnSeat == localSeatIndex;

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
                HoleCardCount = seat.HoleCards.Count,
                LastActionLabel = seat.Occupied ? seat.LastActionLabel : string.Empty,
                RevealedCards = seat.Occupied && _phase == RoundPhase.Showdown && !isLocal ? seat.HoleCards.Take(12).ToArray() : []
            };
        }

        var pileStart = Math.Max(0, _discard.Count - 4);
        var board = _discard.Skip(pileStart).ToArray();
        var seatedHumans = SeatedHumanIds();
        var snapshot = new PokerRoomSnapshot
        {
            RoomId = _matchId.ToString("D"),
            GameCode = CardGameModeCatalog.Ultima.Code,
            GameKind = CardGameModeCatalog.Ultima.GameKind,
            HandId = _handId,
            ReplayEnabled = false,
            AllowBots = _allowBots,
            IsPersistentWallet = !_allowBots,
            MaxSeats = MaxSeats,
            SmallBlind = _stakeVote.Stake,
            BigBlind = _stakeVote.Stake,
            DefaultBuyIn = DefaultBuyIn,
            CenterBoardSlotCount = Math.Max(1, board.Length),
            PotTotal = _potTotal,
            CanCheck = canAct,
            LocalCanRaise = canAct && localSeat!.HoleCards.Count == 2,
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
            RoundStats = _phase == RoundPhase.Showdown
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
            CommunityCards = board,
            CommunityCardSeats = Enumerable.Repeat(-1, board.Length).ToArray(),
            Scenery = Scenery,
            RoundStake = _stakeVote.Stake,
            ActiveColor = _activeColor,
            PlayDirection = _direction,
            DrawPileCount = _drawPile.Count,
            LocalHasDrawn = canAct && _drawnCardIndex >= 0,
            LocalPlayableCardIndices = localSeat is not null ? PlayableIndices(localSeat) : [],
            StakeOptions = StakeOptions,
            StakeVote = _stakeVote.CreateSnapshot(userId, localSeat is not null, seatedHumans.Length)
        };

        return new PokerServerMessage
        {
            Type = "snapshot",
            Snapshot = snapshot,
            PrivateHoleCards = localSeat is not null && !localSeat.WaitingForNextHand ? localSeat.HoleCards.ToArray() : []
        };
    }

    private enum RoundPhase
    {
        WaitingForPlayers = 0,
        Shuffling = 1,
        Playing = 2,
        Showdown = 6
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
        public List<PokerCard> HoleCards { get; } = new(16);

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
            HoleCards.Clear();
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
            HoleCards.Clear();
        }
    }
}

/// <summary>Tables whose per-round stake is set by the room and can be changed by a unanimous vote.</summary>
public interface IRoundStakeTable
{
    long RoundStake { get; }
}

/// <summary>Room sceneries offered when creating a room (the client builds the matching set dressing).</summary>
public static class RoomSceneries
{
    public const string BasementBar = "basement-bar";
    public const string PartyHall = "party-hall";
    public const string Default = BasementBar;

    public static readonly string[] All = [BasementBar, PartyHall];

    public static string Normalize(string? scenery) =>
        All.FirstOrDefault(candidate => string.Equals(candidate, scenery?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Default;
}
