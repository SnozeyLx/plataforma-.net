namespace Games.MassiveServer.Services;

/// <summary>Authoritative Truco Paulista (1v1 / 2v2, Vira + dynamic Manilhas, Truco 3/6/9/12) table engine.</summary>
public sealed class TrucoTableEngine : ITableGameEngine
{
    private const int MaxSeats = 4;
    private const float TurnTimeLimitSeconds = 20f;
    private const float DisconnectGraceSeconds = 30f;
    private const float ShufflePhaseSeconds = 1.1f;
    private const float BotThinkSeconds = 0.75f;
    private const float ShowdownSeconds = 30f;
    private const long StartingWallet = TableGameSupport.DefaultStarterCoins;
    private const int MatchTargetScore = 12;
    private const int TrickContinues = -2;
    private const int TrickDraw = -1;

    // Official Paulista ordering (lowest -> highest): 4, 5, 6, 7, Q(12), J(11), K(13), A(14), 2, 3.
    private static readonly int[] TrucoRankOrder = [4, 5, 6, 7, 12, 11, 13, 14, 2, 3];
    private static readonly int[] PreferredSeatOrder = [0, 1, 2, 3];

    private readonly Guid _matchId;
    private bool _allowBots;
    private readonly RankedTableSwitch _ranked = new();
    private readonly Seat[] _seats = Enumerable.Range(0, MaxSeats)
        .Select(index => new Seat(index))
        .ToArray();
    private readonly Dictionary<Guid, TableMemberState> _members = [];
    private readonly List<PokerCard> _deck = new(40);
    private readonly List<PokerCard> _boardCards = new(5); // [0] = Vira, [1..] = cards played in current trick
    private readonly List<PlayedTrickCard> _currentTrickPlays = new(4);
    private readonly List<PokerReplayAction> _actions = [];
    private readonly List<PokerRoundPlayerStat> _lastRoundStats = [];
    private readonly Dictionary<Guid, long> _pendingWalletDeltas = [];

    public bool IsPersistentWallet => !_allowBots;

    public string Scenery { get; set; } = RoomSceneries.Default;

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

    private PokerCommandResult ToggleRankedVote(TableMemberState member)
    {
        var error = _ranked.ToggleVote(member.UserId, _allowBots, SeatedHumanIds(), BotsSeated());
        if (error is not null)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus(error));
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

    private int _handCounter;
    private readonly BotOnlyRounds _botRounds = new();
    private int _botCounter;
    private int _actionSequence;
    private int _nextDeckIndex;
    private int _dealerSeat = -1;
    private int _turnSeat = -1;
    private int _trickNumber;
    private int _stakeMultiplier = 1;
    private int _lastTrucoTeam = -1;
    private int _pendingTrucoFromTeam = -1;
    private int _pendingTrucoTargetMultiplier;
    private int _pendingTrucoResponseSeat = -1;
    private int _teamATrickWins;
    private int _teamBTrickWins;
    private readonly List<int> _trickResults = new(3); // winning team per vaza, -1 = empate
    private int _teamAScore;
    private int _teamBScore;
    private bool _resetScoreOnNextHand;
    private long _potTotal;
    private float _phaseTimer;
    private float _turnSecondsRemaining;
    private float _showdownSecondsRemaining;
    private float _botThinkRemaining;
    private PokerCard? _vira;
    private int _manilhaRank;
    private string _handId = string.Empty;
    private string _serverSalt = string.Empty;
    private string _deckCommitmentHash = string.Empty;
    private string _dealerMessage = "Aguardando Time A (assentos 1/3) e Time B (assentos 2/4)...";
    private readonly TableStartCountdown _startCountdown = new();
    private string _winnerSummary = string.Empty;
    private RoundPhase _phase = RoundPhase.WaitingForPlayers;

    private readonly long _antePerPoint;
    private readonly long _defaultBuyIn;

    /// <param name="roundStake">"Valor da rodada": the ante per point; the default buy-in scales with it.</param>
    public TrucoTableEngine(Guid matchId, bool allowBots, long roundStake = TableStakes.Default)
    {
        _matchId = matchId;
        _allowBots = allowBots;
        _antePerPoint = TableStakes.Normalize(roundStake);
        _defaultBuyIn = TableStakes.BuyInFor(_antePerPoint);
    }

    public void AddMember(Guid userId, string displayName, bool isSpectator, long startingCoins = StartingWallet)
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

        if (IsActivePlayPhase() && _turnSeat == seat.SeatIndex)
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
                if (_phase != RoundPhase.Showdown)
                {
                    return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("A revelação só fica disponível no showdown."));
                }

                member.ShowdownRevealOverride = command.Reveal;
                return new PokerCommandResult(true);
            default:
                return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Comando desconhecido."));
        }
    }

    public byte[] CreateSnapshotMessage(Guid userId) => TableGameSupport.Serialize(CreateSnapshotEvent(userId));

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

            seat.DisconnectGraceRemaining = Math.Max(0f, seat.DisconnectGraceRemaining - deltaSeconds);
            if (seat.DisconnectGraceRemaining <= 0f)
            {
                EvictDisconnectedSeat(seat);
                changed = true;
            }
        }

        if (_phase == RoundPhase.WaitingForPlayers)
        {
            var playable = TeamsReady(out var waiting);
            return _startCountdown.Advance(playable, TableStartCountdown.RosterOf(_seats.Select(seat => seat.Occupied)),
                deltaSeconds, waiting, ref _dealerMessage, BeginHandIfReady) | changed;
        }

        if (_phase == RoundPhase.ShufflingAndDealing)
        {
            _phaseTimer = Math.Max(0f, _phaseTimer - deltaSeconds);
            if (_phaseTimer <= 0f)
            {
                DealCardsAfterShuffle();
                changed = true;
            }

            return changed;
        }

        if (_phase == RoundPhase.Showdown)
        {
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
        }

        if (!IsActivePlayPhase())
        {
            return changed;
        }

        var activeSeat = _turnSeat >= 0 && _turnSeat < MaxSeats ? _seats[_turnSeat] : null;
        if (activeSeat is null || !activeSeat.Occupied || !activeSeat.ParticipatedInCurrentHand)
        {
            return changed;
        }

        if (activeSeat.IsBot)
        {
            // The turn clock also runs for bots: a stuck or failing decision must never stall the table.
            _turnSecondsRemaining = Math.Max(0f, _turnSecondsRemaining - deltaSeconds);
            if (_turnSecondsRemaining <= 0f)
            {
                AutoActOnTimeout(activeSeat, "Tempo esgotado");
                return true;
            }

            _botThinkRemaining = Math.Max(0f, _botThinkRemaining - deltaSeconds);
            if (_botThinkRemaining <= 0f)
            {
                try
                {
                    ExecuteBotTurn(activeSeat);
                }
                catch (Exception)
                {
                    AutoActOnTimeout(activeSeat, "Tempo esgotado");
                }

                return true;
            }

            return changed;
        }

        _turnSecondsRemaining = Math.Max(0f, _turnSecondsRemaining - deltaSeconds);
        if (_turnSecondsRemaining <= 0f)
        {
            AutoActOnTimeout(activeSeat, "Tempo esgotado");
            return true;
        }

        return changed;
    }

    public IReadOnlyList<PokerWalletSettlement> DrainPendingWalletSettlements() =>
        TableGameSupport.DrainPendingWalletSettlements(_allowBots, _pendingWalletDeltas);

    private PokerCommandResult Sit(TableMemberState member, PokerClientCommand command)
    {
        if (_ranked.Requested)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("A mesa está passando a valer moedas. Sente-se quando a próxima mão começar."));
        }

        if (member.SeatIndex >= 0)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Você já está sentado na mesa."));
        }

        var seatIndex = command.SeatIndex;
        if (seatIndex < 0 || seatIndex >= MaxSeats)
        {
            seatIndex = FindPreferredAvailableSeat();
        }

        if (seatIndex < 0 || seatIndex >= MaxSeats)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Todos os 4 assentos de Truco estão ocupados."));
        }

        if (_seats[seatIndex].Occupied)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Este assento já está ocupado."));
        }

        if (member.Wallet < _antePerPoint)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Saldo insuficiente para jogar Truco."));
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
        var wasPlaying = IsActivePlayPhase() && seat.ParticipatedInCurrentHand;
        var team = seat.TeamIndex;
        var seatIndex = seat.SeatIndex;
        member.Wallet = TableGameSupport.SafeAdd(member.Wallet, seat.Stack);
        member.SeatIndex = -1;
        if (_allowBots && member.Wallet < _antePerPoint)
        {
            member.Wallet = StartingWallet;
        }
        seat.Clear();

        RecordWalletSettlements();
        HandleSeatLeft(seatIndex, team, wasPlaying, "Desistência na saída da mesa");
        return new PokerCommandResult(true);
    }

    private PokerCommandResult AddBot(long requestedBuyIn)
    {
        if (!_allowBots)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Bots desativados nesta sala."));
        }

        if (_ranked.Requested)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Todos votaram para valer moedas. Bots não podem entrar."));
        }

        var seatIndex = FindPreferredAvailableSeat();
        if (seatIndex < 0)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Todos os assentos estão ocupados."));
        }

        _botCounter++;
        _seats[seatIndex].ResetForOccupant(
            isBot: true,
            playerId: "bot-" + _botCounter,
            displayName: "Bot Truco #" + _botCounter,
            avatarId: "bot_" + (_botCounter % 5),
            victoryAnimId: "victory_cheers",
            stack: StartingWallet,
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

        var wasPlaying = IsActivePlayPhase() && seat.ParticipatedInCurrentHand;
        var team = seat.TeamIndex;
        var seatIndex = seat.SeatIndex;
        seat.Clear();
        HandleSeatLeft(seatIndex, team, wasPlaying, "Bot removido");
        return new PokerCommandResult(true);
    }

    private PokerCommandResult ApplyPlayerAction(TableMemberState member, PokerClientCommand command)
    {
        if (!IsActivePlayPhase())
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Aguarde o início da mão de Truco."));
        }

        if (member.SeatIndex < 0 || member.SeatIndex != _turnSeat)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Ainda não é a sua vez."));
        }

        if (command.SequenceNumber <= member.LastActionSequence)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Ação duplicada ou expirada."));
        }

        var seat = _seats[member.SeatIndex];
        member.LastActionSequence = command.SequenceNumber;

        if (_phase == RoundPhase.TrucoChallenge)
        {
            return HandleTrucoChallengeAction(seat, command.ActionType);
        }

        switch (command.ActionType)
        {
            case 0: // Fold -> Correr da mão
                seat.LastActionLabel = "Correu";
                RecordReplayAction(seat, 0, _stakeMultiplier);
                ResolveHandWin(1 - seat.TeamIndex, seat.DisplayName + " correu!");
                return new PokerCommandResult(true);

            case 4: // Raise -> Pedir Truco / 6 / 9 / 12
            case 5: // AllIn -> Pedir Truco / 6 / 9 / 12
                return TryRaiseTruco(seat);

            case 1: // Check -> Jogar carta
            case 2: // Call -> Jogar carta
            case 3: // Bet -> Jogar carta
                return PlayCard(seat, (int)command.TargetAmount);

            default:
                return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Ação inválida no Truco."));
        }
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

    private PokerCommandResult RequestReplay(string requestedHandId)
    {
        if (!string.Equals(requestedHandId, _handId, StringComparison.Ordinal)
            || _deck.Count != 40
            || _phase != RoundPhase.Showdown)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Replay indisponível para esta mão."));
        }

        var replay = new PokerHandReplay
        {
            HandId = _handId,
            DeckCommitmentHash = _deckCommitmentHash,
            ServerSalt = _serverSalt,
            FullDeckOrder = _deck.ToArray(),
            Actions = _actions.ToArray(),
            IsCommitmentVerified = string.Equals(
                TableGameSupport.ComputeDeckHash(_deck, _serverSalt),
                _deckCommitmentHash,
                StringComparison.Ordinal)
        };
        return new PokerCommandResult(false, TableGameSupport.Serialize(new PokerServerMessage
        {
            Type = "replay",
            Replay = replay
        }));
    }

    /// <summary>Truco is 1x1 or 2x2 only; a 2x1 table waits for the missing partner (or a bot).</summary>
    private bool TeamsReady(out string waitingMessage)
    {
        var teamACount = _seats.Count(seat => seat.TeamIndex == 0 && seat.Occupied && seat.Stack >= _antePerPoint);
        var teamBCount = _seats.Count(seat => seat.TeamIndex == 1 && seat.Occupied && seat.Stack >= _antePerPoint);
        waitingMessage = teamACount == 0 || teamBCount == 0
            ? string.Empty
            : teamACount != teamBCount
                ? "Times desequilibrados (" + teamACount + "x" + teamBCount + "). Aguarde mais um jogador ou adicione um bot."
                : string.Empty;
        return teamACount > 0 && teamACount == teamBCount;
    }

    private void BeginHandIfReady()
    {
        if (_phase != RoundPhase.WaitingForPlayers)
        {
            return;
        }

        if (!TeamsReady(out var waiting))
        {
            if (waiting.Length > 0) _dealerMessage = waiting;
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

        if (_resetScoreOnNextHand)
        {
            _teamAScore = 0;
            _teamBScore = 0;
            _resetScoreOnNextHand = false;
        }

        _handCounter++;
        _handId = "truco-" + _handCounter.ToString("D4");
        _actionSequence = 0;
        _actions.Clear();
        _lastRoundStats.Clear();
        _boardCards.Clear();
        _currentTrickPlays.Clear();
        _potTotal = 0;
        _trickNumber = 1;
        _stakeMultiplier = 1;
        _lastTrucoTeam = -1;
        _pendingTrucoFromTeam = -1;
        _pendingTrucoTargetMultiplier = 0;
        _pendingTrucoResponseSeat = -1;
        _teamATrickWins = 0;
        _teamBTrickWins = 0;
        _trickResults.Clear();
        _vira = null;
        _manilhaRank = 0;
        _winnerSummary = string.Empty;

        foreach (var member in _members.Values)
        {
            member.ShowdownRevealOverride = false;
        }

        foreach (var seat in _seats)
        {
            if (!seat.Occupied)
            {
                continue;
            }

            seat.PrepareHand(waiting: seat.Stack < _antePerPoint);
        }

        _dealerSeat = FindNextParticipatingSeatAfter(_dealerSeat);
        _deck.Clear();
        for (var suit = 0; suit < 4; suit++)
        {
            foreach (var rank in TrucoRankOrder)
            {
                _deck.Add(new PokerCard
                {
                    Suit = suit,
                    Rank = rank,
                    DeckIndex = _deck.Count
                });
            }
        }

        TableGameSupport.ShuffleWithCommitment(_deck, out _serverSalt, out _deckCommitmentHash);
        _phase = RoundPhase.ShufflingAndDealing;
        _phaseTimer = ShufflePhaseSeconds;
        _dealerMessage = "Embaralhando baralho de Truco (40 cartas)...";
    }

    private void DealCardsAfterShuffle()
    {
        _nextDeckIndex = 0;
        foreach (var seat in _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand))
        {
            var ante = Math.Min(seat.Stack, _antePerPoint);
            seat.Stack -= ante;
            seat.CurrentBet = ante;
            seat.TotalHandContribution = ante;
            _potTotal += ante;
            seat.LastActionLabel = "Vale 1 (" + ante + ")";
        }

        var dealOrder = GetClockwiseParticipatingSeatsAfter(_dealerSeat);
        for (var round = 0; round < 3; round++)
        {
            foreach (var seatIndex in dealOrder)
            {
                _seats[seatIndex].HoleCards.Add(_deck[_nextDeckIndex++]);
            }
        }

        _vira = _deck[_nextDeckIndex++];
        _manilhaRank = NextManilhaRank(_vira.Rank);
        _boardCards.Clear();
        _boardCards.Add(_vira);
        _currentTrickPlays.Clear();

        _phase = RoundPhase.PlayingTrick;
        _turnSeat = dealOrder[0];
        PrepareTurn();
    }

    private PokerCommandResult TryRaiseTruco(Seat seat, bool preserveOriginalTurnSeat = false)
    {
        if (_stakeMultiplier >= 12 || _lastTrucoTeam == seat.TeamIndex)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Você já pediu aumento ou o valor máximo (12) já foi atingido."));
        }

        var nextMultiplier = _stakeMultiplier switch
        {
            1 => 3,
            3 => 6,
            6 => 9,
            9 => 12,
            _ => 12
        };

        var extraPerSeat = (nextMultiplier - _stakeMultiplier) * _antePerPoint;
        var minRemainingStack = _seats
            .Where(candidate => candidate.Occupied && candidate.ParticipatedInCurrentHand)
            .Min(candidate => candidate.Stack);
        if (minRemainingStack < extraPerSeat)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Fichas insuficientes na mesa para cobrir aumento de Truco."));
        }

        _pendingTrucoFromTeam = seat.TeamIndex;
        _pendingTrucoTargetMultiplier = nextMultiplier;
        if (!preserveOriginalTurnSeat)
        {
            _pendingTrucoResponseSeat = _turnSeat;
        }
        _lastTrucoTeam = seat.TeamIndex;
        _phase = RoundPhase.TrucoChallenge;

        seat.LastActionLabel = ChallengeLabel(nextMultiplier) + "!";
        RecordReplayAction(seat, 4, nextMultiplier);

        var defenderSeat = FindNextParticipatingSeatOfTeamAfter(1 - seat.TeamIndex, seat.SeatIndex);
        _turnSeat = defenderSeat >= 0 ? defenderSeat : _turnSeat;
        PrepareTurn();
        return new PokerCommandResult(true);
    }

    private PokerCommandResult HandleTrucoChallengeAction(Seat defenderSeat, int actionType)
    {
        if (actionType == 0) // Fold -> Correr
        {
            defenderSeat.LastActionLabel = "Correu do " + ChallengeLabel(_pendingTrucoTargetMultiplier);
            RecordReplayAction(defenderSeat, 0, _stakeMultiplier);
            ResolveHandWin(_pendingTrucoFromTeam, defenderSeat.DisplayName + " correu!");
            return new PokerCommandResult(true);
        }

        if (actionType is 4 or 5 && _pendingTrucoTargetMultiplier < 12)
        {
            var counterTarget = _pendingTrucoTargetMultiplier switch
            {
                3 => 6,
                6 => 9,
                9 => 12,
                _ => 12
            };
            var totalExtraNeeded = (counterTarget - _stakeMultiplier) * _antePerPoint;
            var minRemainingStack = _seats
                .Where(candidate => candidate.Occupied && candidate.ParticipatedInCurrentHand)
                .Min(candidate => candidate.Stack);
            if (minRemainingStack < totalExtraNeeded)
            {
                return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Fichas insuficientes na mesa para pedir " + ChallengeLabel(counterTarget) + "."));
            }

            // Accept current jump and immediately counter-raise while preserving whose card turn it is!
            CommitTrucoMultiplier(_pendingTrucoTargetMultiplier);
            return TryRaiseTruco(defenderSeat, preserveOriginalTurnSeat: true);
        }

        if (actionType is 1 or 2)
        {
            CommitTrucoMultiplier(_pendingTrucoTargetMultiplier);
            defenderSeat.LastActionLabel = "Aceitou " + _stakeMultiplier + "!";
            RecordReplayAction(defenderSeat, 2, _stakeMultiplier);
            _phase = RoundPhase.PlayingTrick;
            _turnSeat = _pendingTrucoResponseSeat;
            _pendingTrucoFromTeam = -1;
            _pendingTrucoTargetMultiplier = 0;
            _pendingTrucoResponseSeat = -1;
            PrepareTurn();
            return new PokerCommandResult(true);
        }

        return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Responda ao desafio: Aceitar (Check/Call), Correr (Fold) ou Aumentar (Raise)."));
    }

    private void CommitTrucoMultiplier(int targetMultiplier)
    {
        var extraPerSeat = Math.Max(0, targetMultiplier - _stakeMultiplier) * _antePerPoint;
        foreach (var candidate in _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand))
        {
            var paid = Math.Min(candidate.Stack, extraPerSeat);
            candidate.Stack -= paid;
            candidate.CurrentBet += paid;
            candidate.TotalHandContribution += paid;
            _potTotal += paid;
        }

        _stakeMultiplier = targetMultiplier;
    }

    private PokerCommandResult PlayCard(Seat seat, int requestedCardIndex)
    {
        if (seat.HoleCards.Count == 0)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Você não tem cartas restantes."));
        }

        var cardIndex = requestedCardIndex >= 0 && requestedCardIndex < seat.HoleCards.Count
            ? requestedCardIndex
            : 0;
        var card = seat.HoleCards[cardIndex];
        seat.HoleCards.RemoveAt(cardIndex);

        var label = TableGameSupport.RankLabel(card.Rank) + TableGameSupport.SuitSymbol(card.Suit);
        seat.LastActionLabel = "Jogou " + label;
        _boardCards.Add(card);
        _currentTrickPlays.Add(new PlayedTrickCard(seat.SeatIndex, seat.TeamIndex, card, GetCardPower(card, _manilhaRank)));
        RecordReplayAction(seat, 2, card.DeckIndex);

        if (!IsTrickComplete())
        {
            _turnSeat = FindNextTrickPlayerAfter(seat.SeatIndex);
            PrepareTurn();
            return new PokerCommandResult(true);
        }

        ResolveCompletedTrick();
        return new PokerCommandResult(true);
    }

    private void ResolveCompletedTrick()
    {
        var bestPower = _currentTrickPlays.Max(play => play.Power);
        var topPlays = _currentTrickPlays.Where(play => play.Power == bestPower).ToArray();
        var topTeams = topPlays.Select(play => play.TeamIndex).Distinct().ToArray();
        var trickWinner = topTeams.Length == 1 ? topTeams[0] : -1;
        if (trickWinner == 0)
        {
            _teamATrickWins++;
        }
        else if (trickWinner == 1)
        {
            _teamBTrickWins++;
        }

        _trickResults.Add(trickWinner);
        var handWinner = DecideHandWinner(_trickResults);
        if (handWinner == TrickDraw)
        {
            ResolveHandDraw();
            return;
        }

        if (handWinner >= 0)
        {
            var reason = trickWinner < 0
                ? "Empate na " + _trickNumber + "ª vaza — vale quem fez a primeira"
                : "Venceu a " + _trickNumber + "ª vaza";
            ResolveHandWin(handWinner, reason);
            return;
        }

        // The trick winner leads the next one; after a tie, whoever played the first top card leads.
        var nextLeader = topPlays[0].SeatIndex;
        if (!_seats[nextLeader].Occupied || !_seats[nextLeader].ParticipatedInCurrentHand)
        {
            nextLeader = FindNextParticipatingSeatAfter(nextLeader);
        }

        _trickNumber++;
        _currentTrickPlays.Clear();
        _boardCards.Clear();
        if (_vira is not null)
        {
            _boardCards.Add(_vira);
        }

        _turnSeat = nextLeader;
        PrepareTurn();
    }

    /// <summary>
    /// Truco Paulista: 2 vazas win; a tied 1st vaza is decided by the 2nd (or 3rd); a tie after a won 1st vaza
    /// goes to whoever won the 1st; three ties = nobody wins. Returns team, <see cref="TrickDraw"/> or <see cref="TrickContinues"/>.
    /// </summary>
    public static int DecideHandWinner(IReadOnlyList<int> trickResults)
    {
        var teamAWins = trickResults.Count(result => result == 0);
        var teamBWins = trickResults.Count(result => result == 1);
        if (teamAWins >= 2)
        {
            return 0;
        }

        if (teamBWins >= 2)
        {
            return 1;
        }

        if (trickResults.Count == 2)
        {
            if (trickResults[0] == -1 && trickResults[1] != -1)
            {
                return trickResults[1];
            }

            if (trickResults[0] != -1 && trickResults[1] == -1)
            {
                return trickResults[0];
            }

            return TrickContinues;
        }

        if (trickResults.Count >= 3)
        {
            if (trickResults[2] != -1)
            {
                return trickResults[2];
            }

            return trickResults[0] != -1 ? trickResults[0] : TrickDraw;
        }

        return TrickContinues;
    }

    private void ResolveHandDraw()
    {
        _phase = RoundPhase.Showdown;
        _turnSeat = -1;
        _turnSecondsRemaining = 0;
        _showdownSecondsRemaining = ShowdownSeconds;

        foreach (var seat in _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand))
        {
            seat.Stack += seat.TotalHandContribution;
            seat.FinalHandDescription = "Mão empatada";
            _lastRoundStats.Add(new PokerRoundPlayerStat
            {
                SeatIndex = seat.SeatIndex,
                DisplayName = seat.DisplayName,
                IsBot = seat.IsBot,
                IsReadyForNextRound = seat.IsBot,
                TotalBet = seat.TotalHandContribution,
                NetDelta = seat.Stack - seat.HandStartStack,
                FinalStack = seat.Stack,
                StatusLabel = "Empate",
                HandDescription = seat.FinalHandDescription,
                RevealedCards = seat.HoleCards.ToArray()
            });
        }

        _potTotal = 0;
        _winnerSummary = "Três vazas empatadas — ninguém pontua, apostas devolvidas.";
        _dealerMessage = _winnerSummary;
        RecordWalletSettlements();
    }

    private void ResolveHandWin(int winningTeam, string reason)
    {
        _phase = RoundPhase.Showdown;
        _turnSeat = -1;
        _turnSecondsRemaining = 0;
        _showdownSecondsRemaining = ShowdownSeconds;

        var winners = _seats
            .Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand && seat.TeamIndex == winningTeam)
            .ToArray();
        if (winners.Length > 0 && _potTotal > 0)
        {
            var share = _potTotal / winners.Length;
            var remainder = _potTotal % winners.Length;
            for (var i = 0; i < winners.Length; i++)
            {
                winners[i].Stack += share + (i == 0 ? remainder : 0);
                winners[i].IsWinner = true;
            }
        }

        var teamName = winningTeam == 0 ? "Time A" : "Time B";
        if (winningTeam == 0)
        {
            _teamAScore += _stakeMultiplier;
        }
        else
        {
            _teamBScore += _stakeMultiplier;
        }

        _winnerSummary = teamName + " venceu (Vale " + _stakeMultiplier + ") — " + reason
            + " | Placar " + _teamAScore + " x " + _teamBScore;
        if (_teamAScore >= MatchTargetScore || _teamBScore >= MatchTargetScore)
        {
            _winnerSummary += " — " + teamName + " fechou a partida!";
            _resetScoreOnNextHand = true;
        }
        _dealerMessage = _winnerSummary;

        foreach (var seat in _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand))
        {
            var won = seat.TeamIndex == winningTeam;
            var delta = seat.Stack - seat.HandStartStack;
            seat.FinalHandDescription = won ? "Vitória (" + teamName + ")" : "Derrota";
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
                RevealedCards = seat.HoleCards.ToArray()
            });
        }

        RecordWalletSettlements();
    }

    private void FinishShowdownAndPrepareNext()
    {
        foreach (var seat in _seats)
        {
            if (!seat.Occupied)
            {
                continue;
            }

            if (seat.Stack < _antePerPoint)
            {
                if (seat.IsBot)
                {
                    seat.Stack = StartingWallet;
                    seat.LastActionLabel = "Bot recomprado";
                }
                else
                {
                    var owner = _members.Values.FirstOrDefault(member => member.SeatIndex == seat.SeatIndex);
                    if (owner is not null)
                    {
                        owner.Wallet = TableGameSupport.SafeAdd(owner.Wallet, seat.Stack);
                        owner.SeatIndex = -1;
                        if (_allowBots && owner.Wallet < _antePerPoint)
                        {
                            owner.Wallet = StartingWallet;
                        }
                    }

                    seat.Clear();
                }
            }
        }

        RecordWalletSettlements();
        _phase = RoundPhase.WaitingForPlayers;
        _turnSeat = -1;
        _boardCards.Clear();
        _currentTrickPlays.Clear();
        _lastRoundStats.Clear();
        _dealerMessage = "Aguardando Time A e Time B para nova mão de Truco...";
        BeginHandIfReady();
        if (_phase == RoundPhase.WaitingForPlayers)
        {
            ResetToWaiting(_dealerMessage);
        }
    }

    private bool RemoveBustedPracticeHumans()
    {
        if (!_allowBots)
        {
            return false;
        }

        var removed = false;
        foreach (var seat in _seats.Where(seat => seat.Occupied && !seat.IsBot && seat.Stack < _antePerPoint).ToArray())
        {
            var owner = _members.Values.FirstOrDefault(member => member.SeatIndex == seat.SeatIndex);
            if (owner is not null)
            {
                owner.Wallet = TableGameSupport.SafeAdd(owner.Wallet, seat.Stack);
                owner.SeatIndex = -1;
                if (owner.Wallet < _antePerPoint)
                {
                    owner.Wallet = StartingWallet;
                }
            }

            seat.Clear();
            removed = true;
        }

        return removed;
    }

    private void ExecuteBotTurn(Seat bot)
    {
        var powers = bot.HoleCards.Select(card => GetCardPower(card, _manilhaRank)).ToArray();
        var manilhas = powers.Count(power => power >= 100);
        var strongCards = powers.Count(power => power >= 8); // 2, 3 or manilha

        if (_phase == RoundPhase.TrucoChallenge)
        {
            if (manilhas >= 2 && _pendingTrucoTargetMultiplier < 12 && _lastTrucoTeam != bot.TeamIndex)
            {
                var raised = HandleTrucoChallengeAction(bot, 4);
                if (raised.StateChanged)
                {
                    return;
                }
            }

            var accept = manilhas >= 1 || (strongCards >= 2 && _pendingTrucoTargetMultiplier <= 3);
            HandleTrucoChallengeAction(bot, accept ? 2 : 0);
            return;
        }

        if (_stakeMultiplier == 1 && _lastTrucoTeam != bot.TeamIndex && manilhas >= 1 && strongCards >= 2)
        {
            if (TryRaiseTruco(bot).StateChanged)
            {
                return;
            }
        }

        var order = Enumerable.Range(0, bot.HoleCards.Count).OrderBy(index => powers[index]).ToArray();
        int chosen;
        if (_currentTrickPlays.Count == 0)
        {
            // Leading: open with the strongest card that is not a manilha (keep manilhas for later).
            var nonManilha = order.Where(index => powers[index] < 100).ToArray();
            chosen = nonManilha.Length > 0 ? nonManilha[^1] : order[0];
        }
        else
        {
            var best = _currentTrickPlays.OrderByDescending(play => play.Power).First();
            if (best.TeamIndex == bot.TeamIndex)
            {
                chosen = order[0]; // partner is winning: discard the weakest card
            }
            else
            {
                var beating = order.Where(index => powers[index] > best.Power).ToArray();
                chosen = beating.Length > 0 ? beating[0] : order[0];
            }
        }

        PlayCard(bot, chosen);
    }

    private void AutoActOnTimeout(Seat seat, string label)
    {
        if (_phase == RoundPhase.TrucoChallenge)
        {
            seat.LastActionLabel = label;
            HandleTrucoChallengeAction(seat, 0);
            return;
        }

        seat.LastActionLabel = label;
        PlayCard(seat, 0);
    }

    private void EvictDisconnectedSeat(Seat seat)
    {
        var wasPlaying = IsActivePlayPhase() && seat.ParticipatedInCurrentHand;
        var team = seat.TeamIndex;
        var owner = _members.Values.FirstOrDefault(member => member.SeatIndex == seat.SeatIndex);
        if (owner is not null)
        {
            owner.Wallet = TableGameSupport.SafeAdd(owner.Wallet, seat.Stack);
            owner.SeatIndex = -1;
        }

        var seatIndex = seat.SeatIndex;
        seat.Clear();
        RecordWalletSettlements();
        HandleSeatLeft(seatIndex, team, wasPlaying, "Desconexão na mão");
    }

    /// <summary>Keeps the hand playable after a seat empties mid-hand (no stuck turn, no orphan challenge).</summary>
    private void HandleSeatLeft(int seatIndex, int team, bool wasPlaying, string reason)
    {
        if (!wasPlaying)
        {
            if (_phase != RoundPhase.Showdown && CountOccupiedSeats() < 2)
            {
                ResetToWaiting("Aguardando Time A (assentos 1/3) e Time B (assentos 2/4)...");
            }

            return;
        }

        if (!TeamHasParticipatingPlayer(team))
        {
            ResolveHandWin(1 - team, reason);
            return;
        }

        if (_phase == RoundPhase.TrucoChallenge)
        {
            if (_pendingTrucoResponseSeat == seatIndex)
            {
                _pendingTrucoResponseSeat = FindNextTrickPlayerAfter(seatIndex);
            }

            if (_turnSeat == seatIndex)
            {
                _turnSeat = FindNextParticipatingSeatOfTeamAfter(team, seatIndex);
                PrepareTurn();
            }

            return;
        }

        if (IsTrickComplete())
        {
            ResolveCompletedTrick();
        }
        else if (_turnSeat == seatIndex)
        {
            _turnSeat = FindNextTrickPlayerAfter(seatIndex);
            PrepareTurn();
        }
    }

    private void PrepareTurn()
    {
        _turnSecondsRemaining = TurnTimeLimitSeconds;
        _botThinkRemaining = BotThinkSeconds;
        var seat = _turnSeat >= 0 ? _seats[_turnSeat] : null;
        if (seat is null)
        {
            _dealerMessage = string.Empty;
            return;
        }

        _dealerMessage = _phase == RoundPhase.TrucoChallenge
            ? seat.DisplayName + ": Aceita " + ChallengeLabel(_pendingTrucoTargetMultiplier) + " ou corre?"
            : seat.DisplayName + " — Vaza " + _trickNumber + " (Vale " + _stakeMultiplier + ")";
    }

    private int FindPreferredAvailableSeat()
    {
        var teamACount = _seats.Count(seat => seat.Occupied && seat.TeamIndex == 0);
        var teamBCount = _seats.Count(seat => seat.Occupied && seat.TeamIndex == 1);
        var targetTeam = teamBCount < teamACount ? 1 : 0;

        foreach (var index in PreferredSeatOrder)
        {
            if (!_seats[index].Occupied && _seats[index].TeamIndex == targetTeam)
            {
                return index;
            }
        }

        return Array.FindIndex(_seats, seat => !seat.Occupied);
    }

    private int FindNextParticipatingSeatAfter(int afterSeat)
    {
        for (var offset = 1; offset <= MaxSeats; offset++)
        {
            var index = ((afterSeat < 0 ? -1 : afterSeat) + offset) % MaxSeats;
            var seat = _seats[index];
            if (seat.Occupied && seat.ParticipatedInCurrentHand)
            {
                return index;
            }
        }

        return -1;
    }

    private int FindNextTrickPlayerAfter(int currentSeat)
    {
        var playedSeats = _currentTrickPlays.Select(play => play.SeatIndex).ToHashSet();
        for (var offset = 1; offset <= MaxSeats; offset++)
        {
            var index = (currentSeat + offset) % MaxSeats;
            var seat = _seats[index];
            if (seat.Occupied && seat.ParticipatedInCurrentHand && !playedSeats.Contains(index))
            {
                return index;
            }
        }

        return -1;
    }

    private int FindNextParticipatingSeatOfTeamAfter(int teamIndex, int afterSeat)
    {
        for (var offset = 1; offset <= MaxSeats; offset++)
        {
            var index = ((afterSeat < 0 ? -1 : afterSeat) + offset + MaxSeats) % MaxSeats;
            var seat = _seats[index];
            if (seat.Occupied && seat.ParticipatedInCurrentHand && seat.TeamIndex == teamIndex)
            {
                return index;
            }
        }

        return -1;
    }

    private bool IsTrickComplete()
    {
        var playedSeats = _currentTrickPlays.Select(play => play.SeatIndex).ToHashSet();
        return _currentTrickPlays.Count > 0
            && _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand)
                .All(seat => playedSeats.Contains(seat.SeatIndex));
    }

    private List<int> GetClockwiseParticipatingSeatsAfter(int originSeat)
    {
        var list = new List<int>(MaxSeats);
        for (var offset = 1; offset <= MaxSeats; offset++)
        {
            var index = ((originSeat < 0 ? 0 : originSeat) + offset) % MaxSeats;
            var seat = _seats[index];
            if (seat.Occupied && seat.ParticipatedInCurrentHand)
            {
                list.Add(index);
            }
        }

        return list;
    }

    private bool TeamHasParticipatingPlayer(int teamIndex) =>
        _seats.Any(seat => seat.Occupied && seat.ParticipatedInCurrentHand && seat.TeamIndex == teamIndex);

    private bool IsActivePlayPhase() => _phase is RoundPhase.PlayingTrick or RoundPhase.TrucoChallenge;

    private bool AreAllHumansReadyForNextRound() =>
        _seats.Where(seat => seat.Occupied && !seat.IsBot).All(seat => seat.IsReadyForNextRound);

    private int CountOccupiedSeats() => _seats.Count(seat => seat.Occupied);

    private void ResetToWaiting(string message)
    {
        _phase = RoundPhase.WaitingForPlayers;
        _turnSeat = -1;
        _potTotal = 0;
        _boardCards.Clear();
        _currentTrickPlays.Clear();
        _lastRoundStats.Clear();
        _winnerSummary = string.Empty;
        _stakeMultiplier = 1;
        _manilhaRank = 0;
        _vira = null;
        if (CountOccupiedSeats() < 2)
        {
            _teamAScore = 0;
            _teamBScore = 0;
        }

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

    private void RecordReplayAction(Seat seat, int actionType, long amount)
    {
        _actionSequence++;
        _actions.Add(new PokerReplayAction
        {
            Sequence = _actionSequence,
            SeatIndex = seat.SeatIndex,
            ActorName = seat.DisplayName,
            Action = actionType,
            Amount = amount
        });
    }

    private void RecordWalletSettlements() =>
        TableGameSupport.RecordWalletSettlements(
            _allowBots,
            _members.Values,
            seatIndex => _seats[seatIndex].Stack,
            _pendingWalletDeltas);

    private PokerServerMessage CreateSnapshotEvent(Guid userId)
    {
        var member = _members.GetValueOrDefault(userId);
        var localSeatIndex = member?.SeatIndex ?? -1;
        var localSeat = localSeatIndex >= 0 ? _seats[localSeatIndex] : null;
        var canAct = IsActivePlayPhase() && localSeat is not null && _turnSeat == localSeatIndex;

        var seatSnapshots = new PokerSeatSnapshot[MaxSeats];
        for (var i = 0; i < MaxSeats; i++)
        {
            var seat = _seats[i];
            var isLocal = i == localSeatIndex;
            var revealCards = seat.Occupied && !seat.WaitingForNextHand && (isLocal || _phase == RoundPhase.Showdown);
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
                IsActiveTurn = IsActivePlayPhase() && _turnSeat == i,
                IsWinner = seat.IsWinner,
                WaitingForNextHand = seat.WaitingForNextHand,
                IsLocalPlayer = isLocal,
                IsDisconnected = seat.IsDisconnected,
                IsReadyForNextRound = seat.IsReadyForNextRound,
                DisconnectGraceRemaining = seat.DisconnectGraceRemaining,
                TurnSecondsRemaining = _turnSeat == i ? _turnSecondsRemaining : 0,
                HoleCardCount = seat.HoleCards.Count,
                LastActionLabel = seat.Occupied ? seat.LastActionLabel : string.Empty,
                RevealedCards = revealCards ? seat.HoleCards.ToArray() : []
            };
        }

        var canRaise = canAct && localSeat is not null && _lastTrucoTeam != localSeat.TeamIndex
            && ((_phase == RoundPhase.PlayingTrick && _stakeMultiplier < 12)
                || (_phase == RoundPhase.TrucoChallenge && _pendingTrucoTargetMultiplier < 12));

        var snapshot = new PokerRoomSnapshot
        {
            RoomId = _matchId.ToString("D"),
            GameCode = CardGameModeCatalog.Truco.Code,
            GameKind = CardGameModeCatalog.Truco.GameKind,
            HandId = _handId,
            AllowBots = _allowBots,
            IsPersistentWallet = !_allowBots,
            MaxSeats = MaxSeats,
            SmallBlind = _antePerPoint,
            BigBlind = _antePerPoint * _stakeMultiplier,
            DefaultBuyIn = _defaultBuyIn,
            CenterBoardSlotCount = Math.Max(1, _boardCards.Count),
            PotTotal = _potTotal,
            CurrentHighestBet = _stakeMultiplier,
            CallAmountNeeded = _phase == RoundPhase.TrucoChallenge ? _pendingTrucoTargetMultiplier : 0,
            MinRaiseToAmount = _stakeMultiplier switch { 1 => 3, 3 => 6, 6 => 9, _ => 12 },
            MaxBetToAmount = 12,
            CanCheck = canAct,
            LocalCanRaise = canRaise,
            LocalCanToggleReveal = false,
            LocalCardsRevealed = true,
            LocalPlayerReady = localSeat?.IsReadyForNextRound ?? false,
            LocalPlayerDisconnected = localSeat?.IsDisconnected ?? false,
            LocalDisconnectGraceRemaining = localSeat?.DisconnectGraceRemaining ?? 0,
            TurnSecondsRemaining = _turnSeat >= 0 ? _turnSecondsRemaining : 0,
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
            DealerMessage = _manilhaRank > 0 && IsActivePlayPhase()
                ? _dealerMessage + " | Manilha: " + TableGameSupport.RankLabel(_manilhaRank)
                : _dealerMessage,
            WinnerSummary = _winnerSummary,
            DeckCommitmentHash = _deckCommitmentHash,
            Seats = seatSnapshots,
            RankedVote = _ranked.CreateSnapshot(userId, _allowBots, SeatedHumanIds(), BotsSeated()),
            Scenery = Scenery,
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
            CommunityCards = _boardCards.ToArray(),
            CommunityCardSeats = BuildBoardCardSeats(),
            TeamAScore = _teamAScore,
            TeamBScore = _teamBScore,
            TeamATricks = _teamATrickWins,
            TeamBTricks = _teamBTrickWins,
            ManilhaRank = _manilhaRank,
            MatchTargetScore = MatchTargetScore
        };

        return new PokerServerMessage
        {
            Type = "snapshot",
            Snapshot = snapshot,
            PrivateHoleCards = localSeat is not null && !localSeat.WaitingForNextHand
                ? localSeat.HoleCards.ToArray()
                : []
        };
    }

    /// <summary>Seat that played each board card ([0] is the Vira → -1) so clients can place cards in front of players.</summary>
    private int[] BuildBoardCardSeats()
    {
        var seats = new int[_boardCards.Count];
        for (var i = 0; i < seats.Length; i++)
        {
            seats[i] = i == 0 || i - 1 >= _currentTrickPlays.Count ? -1 : _currentTrickPlays[i - 1].SeatIndex;
        }

        return seats;
    }

    public static int NextManilhaRank(int viraRank)
    {
        var index = Array.IndexOf(TrucoRankOrder, viraRank);
        return index < 0 ? 4 : TrucoRankOrder[(index + 1) % TrucoRankOrder.Length];
    }

    public static int GetCardPower(PokerCard card, int manilhaRank)
    {
        if (card.Rank == manilhaRank)
        {
            var suitWeight = card.Suit switch
            {
                3 => 4, // Paus (Zap)
                1 => 3, // Copas
                0 => 2, // Espadas
                2 => 1, // Ouros
                _ => 0
            };
            return 100 + suitWeight;
        }

        return Array.IndexOf(TrucoRankOrder, card.Rank);
    }

    private static string ChallengeLabel(int multiplier) => multiplier switch
    {
        3 => "Truco",
        6 => "Seis",
        9 => "Nove",
        12 => "Doze",
        _ => "Truco"
    };

    private enum RoundPhase
    {
        WaitingForPlayers = 0,
        ShufflingAndDealing = 1,
        PlayingTrick = 2,
        TrucoChallenge = 3,
        Showdown = 6
    }

    private readonly record struct PlayedTrickCard(int SeatIndex, int TeamIndex, PokerCard Card, int Power);

    private sealed class Seat(int seatIndex)
    {
        public int SeatIndex { get; } = seatIndex;
        public int TeamIndex { get; } = seatIndex % 2; // 0,2 -> Time A | 1,3 -> Time B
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
        public List<PokerCard> HoleCards { get; } = new(3);

        public void ResetForOccupant(
            bool isBot,
            string playerId,
            string displayName,
            string avatarId,
            string victoryAnimId,
            long stack,
            bool waitingForNextHand)
        {
            Occupied = true;
            IsBot = isBot;
            PlayerId = playerId;
            DisplayName = displayName;
            AvatarId = avatarId;
            VictoryAnimId = victoryAnimId;
            Stack = stack;
            HandStartStack = stack;
            CurrentBet = 0;
            TotalHandContribution = 0;
            ParticipatedInCurrentHand = false;
            WaitingForNextHand = waitingForNextHand;
            IsWinner = false;
            IsDisconnected = false;
            IsReadyForNextRound = isBot;
            DisconnectGraceRemaining = 0;
            FinalHandDescription = string.Empty;
            LastActionLabel = waitingForNextHand ? "Aguardando mão" : (TeamIndex == 0 ? "Time A" : "Time B");
            HoleCards.Clear();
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
