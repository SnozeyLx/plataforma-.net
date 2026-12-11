using System.Text.Json;

namespace Games.MassiveServer.Services;

/// <summary>Authoritative multiplayer &amp; solo-vs-dealer Blackjack (21) table engine.</summary>
public sealed class BlackjackTableEngine : ITableGameEngine
{
    private const int MaxSeats = 7;
    private const float TurnTimeLimitSeconds = 20f;
    private const float DisconnectGraceSeconds = 30f;
    private const float ShufflePhaseSeconds = 1.0f;
    private const float BotThinkSeconds = 0.75f;
    private const float ShowdownSeconds = 30f;
    private const long StartingWallet = TableGameSupport.DefaultStarterCoins;

    private readonly Guid _matchId;
    private bool _allowBots;
    private readonly RankedTableSwitch _ranked = new();
    private readonly Seat[] _seats = Enumerable.Range(0, MaxSeats)
        .Select(index => new Seat(index))
        .ToArray();
    private readonly Dictionary<Guid, TableMemberState> _members = [];
    private readonly List<PokerCard> _deck = new(104);
    private readonly List<PokerCard> _dealerCards = new(10);
    private readonly List<PokerCard> _visibleDealerCards = new(10);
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
    private int _botCounter;
    private int _actionSequence;
    private int _nextDeckIndex;
    private int _turnSeat = -1;
    private long _potTotal;
    private float _phaseTimer;
    private float _turnSecondsRemaining;
    private float _showdownSecondsRemaining;
    private float _botThinkRemaining;
    private string _handId = string.Empty;
    private string _serverSalt = string.Empty;
    private string _deckCommitmentHash = string.Empty;
    private string _dealerMessage = "Sente-se na mesa para começar o Blackjack (21).";
    private string _winnerSummary = string.Empty;
    private RoundPhase _phase = RoundPhase.WaitingForPlayers;

    private readonly long _baseBet;
    private readonly long _maxBet;
    private readonly long _defaultBuyIn;

    /// <param name="roundStake">"Valor da rodada": the minimum bet; max bet and default buy-in scale with it.</param>
    public BlackjackTableEngine(Guid matchId, bool allowBots, long roundStake = TableStakes.Default)
    {
        _matchId = matchId;
        _allowBots = allowBots;
        _baseBet = TableStakes.Normalize(roundStake);
        _maxBet = _baseBet * 25;
        _defaultBuyIn = TableStakes.BuyInFor(_baseBet);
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

        if (_phase == RoundPhase.PlayerTurns && _turnSeat == seat.SeatIndex && !seat.HasStood && !seat.HasBusted)
        {
            StandSeat(seat, "Desconectou na vez");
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

        if (_phase == RoundPhase.ShufflingAndDealing)
        {
            _phaseTimer = Math.Max(0f, _phaseTimer - deltaSeconds);
            if (_phaseTimer <= 0f)
            {
                DealInitialCards();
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

        if (_phase != RoundPhase.PlayerTurns)
        {
            return changed;
        }

        var turnSeat = _turnSeat >= 0 && _turnSeat < MaxSeats ? _seats[_turnSeat] : null;
        if (turnSeat is null || !turnSeat.Occupied || turnSeat.HasStood || turnSeat.HasBusted)
        {
            AdvanceTurnOrResolve();
            return true;
        }

        if (turnSeat.IsBot)
        {
            // The turn clock also runs for bots: a stuck or failing decision must never stall the table.
            _turnSecondsRemaining = Math.Max(0f, _turnSecondsRemaining - deltaSeconds);
            if (_turnSecondsRemaining <= 0f)
            {
                StandSeat(turnSeat, "Tempo esgotado (Parar)");
                return true;
            }

            _botThinkRemaining = Math.Max(0f, _botThinkRemaining - deltaSeconds);
            if (_botThinkRemaining <= 0f)
            {
                try
                {
                    ExecuteBotTurn(turnSeat);
                }
                catch (Exception)
                {
                    StandSeat(turnSeat, "Tempo esgotado (Parar)");
                }

                return true;
            }

            return changed;
        }

        _turnSecondsRemaining = Math.Max(0f, _turnSecondsRemaining - deltaSeconds);
        if (_turnSecondsRemaining <= 0f)
        {
            StandSeat(turnSeat, "Tempo esgotado (Parar)");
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
            seatIndex = Array.FindIndex(_seats, seat => !seat.Occupied);
        }

        if (seatIndex < 0 || seatIndex >= MaxSeats)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Todos os assentos estão ocupados."));
        }

        var seat = _seats[seatIndex];
        if (seat.Occupied)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Este assento já está ocupado."));
        }

        if (member.Wallet < _baseBet)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Saldo insuficiente para apostar no Blackjack."));
        }

        // Sempre senta com tudo: moedas de treino (mesa com bots) ou o saldo real (mesa valendo).
        var buyIn = member.Wallet;
        member.Wallet = 0;
        member.SeatIndex = seatIndex;

        seat.ResetForOccupant(
            isBot: false,
            playerId: member.UserId.ToString("D"),
            displayName: member.DisplayName,
            avatarId: TableGameSupport.SanitizeToken(command.AvatarId, "avatar_default", 48),
            victoryAnimId: TableGameSupport.SanitizeToken(command.VictoryAnimId, "victory_cheers", TableGameSupport.SeatAnimsMaxLength),
            stack: buyIn,
            waitingForNextHand: _phase != RoundPhase.WaitingForPlayers);

        BeginHandIfReady();
        return new PokerCommandResult(true);
    }

    private PokerCommandResult Stand(TableMemberState member)
    {
        if (member.SeatIndex < 0)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Você não está sentado."));
        }

        var seat = _seats[member.SeatIndex];
        var wasInTurn = _phase == RoundPhase.PlayerTurns && _turnSeat == seat.SeatIndex;
        member.Wallet = TableGameSupport.SafeAdd(member.Wallet, seat.Stack);
        member.SeatIndex = -1;
        if (_allowBots && member.Wallet < _baseBet)
        {
            member.Wallet = StartingWallet;
        }
        seat.Clear();

        RecordWalletSettlements();
        if (wasInTurn)
        {
            AdvanceTurnOrResolve();
        }
        else if (CountOccupiedSeats() == 0)
        {
            ResetToWaiting("Sente-se na mesa para começar o Blackjack (21).");
        }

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

        var seatIndex = Array.FindIndex(_seats, seat => !seat.Occupied);
        if (seatIndex < 0)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Todos os assentos estão ocupados."));
        }

        _botCounter++;
        _seats[seatIndex].ResetForOccupant(
            isBot: true,
            playerId: "bot-" + _botCounter,
            displayName: "Bot 21 #" + _botCounter,
            avatarId: "bot_" + (_botCounter % 5),
            victoryAnimId: "victory_cheers",
            stack: StartingWallet,
            waitingForNextHand: _phase != RoundPhase.WaitingForPlayers);

        BeginHandIfReady();
        return new PokerCommandResult(true);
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

        var wasTurn = _phase == RoundPhase.PlayerTurns && _turnSeat == seat.SeatIndex;
        seat.Clear();
        if (wasTurn)
        {
            AdvanceTurnOrResolve();
        }
        else if (CountOccupiedSeats() == 0)
        {
            ResetToWaiting("Sente-se na mesa para começar o Blackjack (21).");
        }

        return new PokerCommandResult(true);
    }

    private PokerCommandResult ApplyPlayerAction(TableMemberState member, PokerClientCommand command)
    {
        if (_phase != RoundPhase.PlayerTurns && command.ActionType == 3 && member.SeatIndex >= 0)
        {
            return ChooseNextBet(_seats[member.SeatIndex], command.TargetAmount);
        }

        if (_phase != RoundPhase.PlayerTurns)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Aguarde sua vez na rodada."));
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

        switch (command.ActionType)
        {
            case 2: // Call -> Hit
                HitSeat(seat);
                return new PokerCommandResult(true);
            case 0: // Fold -> Stand
            case 1: // Check -> Stand
                StandSeat(seat, "Parou (" + EvaluateHand(seat.HoleCards).Total + ")");
                return new PokerCommandResult(true);
            case 3: // Bet -> Double
            case 4: // Raise -> Double
            case 5: // AllIn -> Double
                if (seat.HoleCards.Count != 2 || seat.Stack < seat.CurrentBet)
                {
                    return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Double só é permitido com 2 cartas e saldo suficiente."));
                }

                DoubleSeat(seat);
                return new PokerCommandResult(true);
            default:
                return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Ação inválida no Blackjack."));
        }
    }

    /// <summary>Stores the wager used on the next deal (between rounds: waiting, shuffling or showdown).</summary>
    private PokerCommandResult ChooseNextBet(Seat seat, long requestedAmount)
    {
        if (_phase == RoundPhase.PlayerTurns)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("A aposta só pode ser alterada entre as rodadas."));
        }

        var upperLimit = Math.Max(_baseBet, Math.Min(_maxBet, seat.Stack));
        seat.ChosenBet = Math.Clamp(requestedAmount > 0 ? requestedAmount : _baseBet, _baseBet, upperLimit);
        seat.LastActionLabel = "Aposta: " + seat.ChosenBet;
        if (_phase == RoundPhase.Showdown)
        {
            seat.IsReadyForNextRound = true;
            if (AreAllHumansReadyForNextRound())
            {
                FinishShowdownAndPrepareNext();
            }
        }
        else if (_phase == RoundPhase.WaitingForPlayers)
        {
            BeginHandIfReady();
        }

        return new PokerCommandResult(true);
    }

    private PokerCommandResult AdvanceShowdown(TableMemberState member)
    {
        if (_phase != RoundPhase.Showdown)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("A rodada ainda não chegou ao showdown."));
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
            || _deck.Count != 104
            || _phase != RoundPhase.Showdown)
        {
            return new PokerCommandResult(false, TableGameSupport.CreateDirectStatus("Replay indisponível para esta rodada."));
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

    private void BeginHandIfReady()
    {
        if (_phase != RoundPhase.WaitingForPlayers
            || CountEligibleSeats() < CardGameModeCatalog.Blackjack.MinPlayersToStart
            || !_seats.Any(seat => seat.Occupied && !seat.IsBot && seat.Stack >= _baseBet))
        {
            // Bots never play against the house on their own.
            return;
        }

        _handCounter++;
        _handId = "bj-" + _handCounter.ToString("D4");
        _actionSequence = 0;
        _actions.Clear();
        _lastRoundStats.Clear();
        _dealerCards.Clear();
        _visibleDealerCards.Clear();
        _potTotal = 0;
        _turnSeat = -1;
        _turnSecondsRemaining = 0;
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

            var noFunds = seat.Stack < _baseBet;
            seat.PrepareHand(noFunds);
        }

        if (CountEligibleSeats() < 1)
        {
            ResetToWaiting("Sente-se com fichas para começar o Blackjack.");
            return;
        }

        _deck.Clear();
        for (var copy = 0; copy < 2; copy++)
        {
            for (var suit = 0; suit < 4; suit++)
            {
                for (var rank = 2; rank <= 14; rank++)
                {
                    _deck.Add(new PokerCard
                    {
                        Suit = suit,
                        Rank = rank,
                        DeckIndex = _deck.Count
                    });
                }
            }
        }

        TableGameSupport.ShuffleWithCommitment(_deck, out _serverSalt, out _deckCommitmentHash);
        _phase = RoundPhase.ShufflingAndDealing;
        _phaseTimer = ShufflePhaseSeconds;
        _dealerMessage = "Embaralhando Blackjack (21)...";
    }

    private void DealInitialCards()
    {
        _nextDeckIndex = 0;
        if (!_seats.Any(seat => seat.Occupied && seat.ParticipatedInCurrentHand && !seat.IsBot))
        {
            ResetToWaiting("Sente-se na mesa para começar o Blackjack (21).");
            return;
        }

        foreach (var seat in _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand))
        {
            var ante = Math.Min(seat.Stack, Math.Max(_baseBet, seat.ChosenBet));
            seat.Stack -= ante;
            seat.CurrentBet = ante;
            seat.TotalHandContribution = ante;
            _potTotal += ante;
            seat.LastActionLabel = "Aposta " + ante;
        }

        for (var round = 0; round < 2; round++)
        {
            foreach (var seat in _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand))
            {
                seat.HoleCards.Add(DrawCard());
            }

            _dealerCards.Add(DrawCard());
        }

        _visibleDealerCards.Add(_dealerCards[0]);

        var dealerEval = EvaluateHand(_dealerCards);
        foreach (var seat in _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand))
        {
            var eval = EvaluateHand(seat.HoleCards);
            if (eval.IsNaturalBlackjack)
            {
                seat.HasStood = true;
                seat.LastActionLabel = "Blackjack!";
            }
        }

        if (dealerEval.IsNaturalBlackjack)
        {
            _dealerMessage = "Dealer abriu Blackjack (21)!";
            ResolveDealerAndShowdown();
            return;
        }

        _phase = RoundPhase.PlayerTurns;
        _turnSeat = FindNextActingSeat(-1);
        if (_turnSeat < 0)
        {
            ResolveDealerAndShowdown();
            return;
        }

        PrepareTurn();
    }

    private PokerCard DrawCard()
    {
        var card = _deck[_nextDeckIndex++];
        return card;
    }

    private void HitSeat(Seat seat)
    {
        seat.HoleCards.Add(DrawCard());
        var eval = EvaluateHand(seat.HoleCards);
        _actionSequence++;
        _actions.Add(new PokerReplayAction
        {
            Sequence = _actionSequence,
            SeatIndex = seat.SeatIndex,
            ActorName = seat.DisplayName,
            Action = 2,
            Amount = eval.Total
        });

        if (eval.Total > 21)
        {
            seat.HasBusted = true;
            seat.HasStood = true;
            seat.LastActionLabel = "Estourou (" + eval.Total + ")";
            AdvanceTurnOrResolve();
            return;
        }

        if (eval.Total == 21)
        {
            seat.HasStood = true;
            seat.LastActionLabel = "21 pontos!";
            AdvanceTurnOrResolve();
            return;
        }

        seat.LastActionLabel = "Pediu (" + eval.Total + ")";
        PrepareTurn();
    }

    private void StandSeat(Seat seat, string label)
    {
        seat.HasStood = true;
        seat.LastActionLabel = label;
        _actionSequence++;
        _actions.Add(new PokerReplayAction
        {
            Sequence = _actionSequence,
            SeatIndex = seat.SeatIndex,
            ActorName = seat.DisplayName,
            Action = 1,
            Amount = EvaluateHand(seat.HoleCards).Total
        });
        AdvanceTurnOrResolve();
    }

    private void DoubleSeat(Seat seat)
    {
        var extraBet = seat.CurrentBet;
        seat.Stack -= extraBet;
        seat.CurrentBet += extraBet;
        seat.TotalHandContribution += extraBet;
        _potTotal += extraBet;
        seat.HoleCards.Add(DrawCard());

        var eval = EvaluateHand(seat.HoleCards);
        _actionSequence++;
        _actions.Add(new PokerReplayAction
        {
            Sequence = _actionSequence,
            SeatIndex = seat.SeatIndex,
            ActorName = seat.DisplayName,
            Action = 4,
            Amount = seat.CurrentBet
        });

        seat.HasBusted = eval.Total > 21;
        seat.HasStood = true;
        seat.LastActionLabel = seat.HasBusted
            ? "Dobrou e estourou (" + eval.Total + ")"
            : "Dobrou (" + eval.Total + ")";
        AdvanceTurnOrResolve();
    }

    private void ExecuteBotTurn(Seat bot)
    {
        var eval = EvaluateHand(bot.HoleCards);
        var dealerUpRank = _dealerCards.Count > 0 ? Math.Min(11, _dealerCards[0].Rank == 14 ? 11 : (_dealerCards[0].Rank >= 10 ? 10 : _dealerCards[0].Rank)) : 10;

        if (bot.HoleCards.Count == 2 && eval.Total == 11 && bot.Stack >= bot.CurrentBet && dealerUpRank <= 10)
        {
            DoubleSeat(bot);
            return;
        }

        if (eval.Total <= 11 || (eval.IsSoft && eval.Total <= 17))
        {
            HitSeat(bot);
            return;
        }

        if (eval.Total >= 17 || (eval.Total >= 13 && dealerUpRank <= 6) || (eval.Total == 12 && dealerUpRank is >= 4 and <= 6))
        {
            StandSeat(bot, "Bot parou (" + eval.Total + ")");
            return;
        }

        HitSeat(bot);
    }

    private void AdvanceTurnOrResolve()
    {
        _turnSeat = FindNextActingSeat(_turnSeat);
        if (_turnSeat < 0)
        {
            ResolveDealerAndShowdown();
            return;
        }

        PrepareTurn();
    }

    private void ResolveDealerAndShowdown()
    {
        _turnSeat = -1;
        _turnSecondsRemaining = 0;
        _phase = RoundPhase.Showdown;
        _showdownSecondsRemaining = ShowdownSeconds;

        var activeNeedsDealerDraw = _seats.Any(seat =>
            seat.Occupied
            && seat.ParticipatedInCurrentHand
            && !seat.HasBusted
            && !EvaluateHand(seat.HoleCards).IsNaturalBlackjack);

        if (activeNeedsDealerDraw)
        {
            while (EvaluateHand(_dealerCards).Total < 17 && _nextDeckIndex < _deck.Count)
            {
                _dealerCards.Add(DrawCard());
            }
        }

        _visibleDealerCards.Clear();
        _visibleDealerCards.AddRange(_dealerCards);

        var dealerEval = EvaluateHand(_dealerCards);
        var winners = new List<string>();

        foreach (var seat in _seats.Where(seat => seat.Occupied && seat.ParticipatedInCurrentHand))
        {
            var playerEval = EvaluateHand(seat.HoleCards);
            long payout = 0;
            string status;

            if (seat.HasBusted)
            {
                status = "Estourou (" + playerEval.Total + ")";
            }
            else if (playerEval.IsNaturalBlackjack && !dealerEval.IsNaturalBlackjack)
            {
                payout = seat.CurrentBet + (seat.CurrentBet * 3) / 2;
                status = "Blackjack 3:2";
            }
            else if (dealerEval.IsNaturalBlackjack && !playerEval.IsNaturalBlackjack)
            {
                status = "Dealer 21";
            }
            else if (dealerEval.Total > 21 || playerEval.Total > dealerEval.Total)
            {
                payout = seat.CurrentBet * 2;
                status = "Venceu (" + playerEval.Total + ")";
            }
            else if (playerEval.Total == dealerEval.Total)
            {
                payout = seat.CurrentBet;
                status = "Empate (" + playerEval.Total + ")";
            }
            else
            {
                status = "Perdeu (" + playerEval.Total + ")";
            }

            seat.Stack += payout;
            seat.IsWinner = payout > seat.CurrentBet;
            seat.FinalHandDescription = playerEval.Total + " pts";
            seat.LastActionLabel = status;
            if (seat.IsWinner)
            {
                winners.Add(seat.DisplayName);
            }

            _lastRoundStats.Add(new PokerRoundPlayerStat
            {
                SeatIndex = seat.SeatIndex,
                DisplayName = seat.DisplayName,
                IsBot = seat.IsBot,
                HasFolded = seat.HasBusted,
                IsWinner = seat.IsWinner,
                IsReadyForNextRound = seat.IsBot,
                TotalBet = seat.TotalHandContribution,
                NetDelta = seat.Stack - seat.HandStartStack,
                FinalStack = seat.Stack,
                StatusLabel = status,
                HandDescription = playerEval.Total + " pts",
                RevealedCards = seat.HoleCards.ToArray()
            });
        }

        var dealerLabel = dealerEval.Total > 21
            ? "Dealer estourou (" + dealerEval.Total + ")"
            : dealerEval.IsNaturalBlackjack
                ? "Dealer Blackjack (21)"
                : "Dealer fez " + dealerEval.Total + " pts";
        _winnerSummary = winners.Count > 0
            ? dealerLabel + " — Vencedores: " + string.Join(", ", winners)
            : dealerLabel;
        _dealerMessage = _winnerSummary;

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

            if (seat.Stack < _baseBet)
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
                        if (_allowBots && owner.Wallet < _baseBet)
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
        _dealerCards.Clear();
        _visibleDealerCards.Clear();
        _lastRoundStats.Clear();
        BeginHandIfReady();
        if (_phase == RoundPhase.WaitingForPlayers)
        {
            ResetToWaiting("Sente-se com fichas para nova rodada de Blackjack.");
        }
    }

    private bool RemoveBustedPracticeHumans()
    {
        if (!_allowBots)
        {
            return false;
        }

        var removed = false;
        foreach (var seat in _seats.Where(seat => seat.Occupied && !seat.IsBot && seat.Stack < _baseBet).ToArray())
        {
            var owner = _members.Values.FirstOrDefault(member => member.SeatIndex == seat.SeatIndex);
            if (owner is not null)
            {
                owner.Wallet = TableGameSupport.SafeAdd(owner.Wallet, seat.Stack);
                owner.SeatIndex = -1;
                if (owner.Wallet < _baseBet)
                {
                    owner.Wallet = StartingWallet;
                }
            }

            seat.Clear();
            removed = true;
        }

        return removed;
    }

    private void EvictDisconnectedSeat(Seat seat)
    {
        var owner = _members.Values.FirstOrDefault(member => member.SeatIndex == seat.SeatIndex);
        if (owner is not null)
        {
            owner.Wallet = TableGameSupport.SafeAdd(owner.Wallet, seat.Stack);
            owner.SeatIndex = -1;
        }

        var wasTurn = _phase == RoundPhase.PlayerTurns && _turnSeat == seat.SeatIndex;
        seat.Clear();
        RecordWalletSettlements();
        if (wasTurn)
        {
            AdvanceTurnOrResolve();
        }
        else if (CountOccupiedSeats() == 0)
        {
            ResetToWaiting("Sente-se na mesa para começar o Blackjack (21).");
        }
    }

    private void PrepareTurn()
    {
        _turnSecondsRemaining = TurnTimeLimitSeconds;
        _botThinkRemaining = BotThinkSeconds;
        var seat = _turnSeat >= 0 ? _seats[_turnSeat] : null;
        _dealerMessage = seat is null
            ? string.Empty
            : seat.DisplayName + ": Pedir (Hit), Parar (Stand) ou Dobrar.";
    }

    private int FindNextActingSeat(int afterSeatIndex)
    {
        for (var i = afterSeatIndex + 1; i < MaxSeats; i++)
        {
            var seat = _seats[i];
            if (seat.Occupied && seat.ParticipatedInCurrentHand && !seat.HasStood && !seat.HasBusted)
            {
                return i;
            }
        }

        return -1;
    }

    private void ResetToWaiting(string message)
    {
        _phase = RoundPhase.WaitingForPlayers;
        _turnSeat = -1;
        _potTotal = 0;
        _dealerCards.Clear();
        _visibleDealerCards.Clear();
        _lastRoundStats.Clear();
        _winnerSummary = string.Empty;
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

    private bool AreAllHumansReadyForNextRound() =>
        _seats.Where(RequiresReadyConfirmation).All(seat => seat.IsReadyForNextRound);

    private static bool RequiresReadyConfirmation(Seat seat) =>
        seat.Occupied && !seat.IsBot && !seat.IsDisconnected;

    private int CountEligibleSeats() => _seats.Count(seat => seat.Occupied && seat.Stack >= _baseBet && !seat.WaitingForNextHand);

    private int CountOccupiedSeats() => _seats.Count(seat => seat.Occupied);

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
        var canAct = _phase == RoundPhase.PlayerTurns && localSeat is not null && _turnSeat == localSeatIndex && !localSeat.HasStood && !localSeat.HasBusted;
        var dealerEval = EvaluateHand(_visibleDealerCards);
        var localEval = localSeat is not null ? EvaluateHand(localSeat.HoleCards) : default;
        var isBettingWindow = _phase is RoundPhase.WaitingForPlayers or RoundPhase.ShufflingAndDealing or RoundPhase.Showdown;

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
                IsDealer = false,
                IsActiveTurn = _phase == RoundPhase.PlayerTurns && _turnSeat == i,
                HasFolded = seat.HasBusted,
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

        var snapshot = new PokerRoomSnapshot
        {
            RoomId = _matchId.ToString("D"),
            GameCode = CardGameModeCatalog.Blackjack.Code,
            GameKind = CardGameModeCatalog.Blackjack.GameKind,
            HandId = _handId,
            AllowBots = _allowBots,
            IsPersistentWallet = !_allowBots,
            MaxSeats = MaxSeats,
            SmallBlind = CardGameModeCatalog.Blackjack.SmallBlind,
            BigBlind = _baseBet,
            DefaultBuyIn = _defaultBuyIn,
            // Dealer row: visible cards plus the face-down hole card while players are acting.
            CenterBoardSlotCount = Math.Max(2, _visibleDealerCards.Count + (_phase == RoundPhase.PlayerTurns ? 1 : 0)),
            PotTotal = _potTotal,
            CurrentHighestBet = localSeat?.CurrentBet ?? 0,
            CallAmountNeeded = isBettingWindow && localSeat is not null ? localSeat.ChosenBet : 0,
            MinRaiseToAmount = _baseBet,
            MaxBetToAmount = localSeat is null
                ? 0
                : isBettingWindow
                    ? Math.Max(_baseBet, Math.Min(_maxBet, localSeat.Stack))
                    : localSeat.CurrentBet + localSeat.Stack,
            CanCheck = canAct,
            LocalCanRaise = canAct && localSeat!.HoleCards.Count == 2 && localSeat.Stack >= localSeat.CurrentBet,
            LocalCanToggleReveal = false,
            LocalCardsRevealed = true,
            LocalPlayerReady = localSeat?.IsReadyForNextRound ?? false,
            LocalPlayerDisconnected = localSeat?.IsDisconnected ?? false,
            LocalDisconnectGraceRemaining = localSeat?.DisconnectGraceRemaining ?? 0,
            TurnSecondsRemaining = _turnSeat >= 0 ? _turnSecondsRemaining : 0,
            ShowdownSecondsRemaining = _showdownSecondsRemaining,
            ReadyPlayersCount = _seats.Count(seat => RequiresReadyConfirmation(seat) && seat.IsReadyForNextRound),
            TotalPlayersCount = _seats.Count(RequiresReadyConfirmation),
            SpectatorCount = _members.Values.Count(candidate => candidate.IsConnected && candidate.IsSpectator),
            LocalPlayerSeated = localSeatIndex >= 0,
            LocalSeatIndex = localSeatIndex,
            LocalWalletBalance = member?.Wallet ?? 0,
            Street = (int)_phase,
            DealerSeat = -1,
            TurnSeat = _turnSeat,
            DealerMessage = _visibleDealerCards.Count > 0 && _phase == RoundPhase.PlayerTurns
                ? _dealerMessage + " (Dealer: " + dealerEval.Total + " | Sua mão: " + localEval.Total + ")"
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
            CommunityCards = _visibleDealerCards.ToArray()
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

    private static BlackjackValue EvaluateHand(IReadOnlyList<PokerCard> cards)
    {
        var total = 0;
        var aces = 0;
        for (var i = 0; i < cards.Count; i++)
        {
            var rank = cards[i].Rank;
            if (rank == 14)
            {
                total += 11;
                aces++;
            }
            else if (rank >= 10)
            {
                total += 10;
            }
            else
            {
                total += rank;
            }
        }

        while (total > 21 && aces > 0)
        {
            total -= 10;
            aces--;
        }

        return new BlackjackValue(total, aces > 0, cards.Count == 2 && total == 21);
    }

    private enum RoundPhase
    {
        WaitingForPlayers = 0,
        ShufflingAndDealing = 1,
        PlayerTurns = 2,
        Showdown = 6
    }

    private readonly record struct BlackjackValue(int Total, bool IsSoft, bool IsNaturalBlackjack);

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
        public long ChosenBet { get; set; } = TableStakes.Default;
        public bool ParticipatedInCurrentHand { get; set; }
        public bool WaitingForNextHand { get; set; }
        public bool HasStood { get; set; }
        public bool HasBusted { get; set; }
        public bool IsWinner { get; set; }
        public bool IsDisconnected { get; set; }
        public bool IsReadyForNextRound { get; set; }
        public float DisconnectGraceRemaining { get; set; }
        public string FinalHandDescription { get; set; } = string.Empty;
        public string LastActionLabel { get; set; } = string.Empty;
        public List<PokerCard> HoleCards { get; } = new(10);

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
            ChosenBet = TableStakes.Default;
            ParticipatedInCurrentHand = false;
            WaitingForNextHand = waitingForNextHand;
            HasStood = false;
            HasBusted = false;
            IsWinner = false;
            IsDisconnected = false;
            IsReadyForNextRound = isBot;
            DisconnectGraceRemaining = 0;
            FinalHandDescription = string.Empty;
            LastActionLabel = waitingForNextHand ? "Aguardando mão" : "Sentou";
            HoleCards.Clear();
        }

        public void PrepareHand(bool waiting)
        {
            WaitingForNextHand = waiting;
            ParticipatedInCurrentHand = !waiting;
            HasStood = waiting;
            HasBusted = false;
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
            ChosenBet = TableStakes.Default;
            ParticipatedInCurrentHand = false;
            WaitingForNextHand = false;
            HasStood = false;
            HasBusted = false;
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
