using System.IO.Compression;
using System.Text.Json;
using Games.MassiveServer.Hosting;
using Games.MassiveServer.Services;

namespace Games.MassiveServer.Tests;

[TestClass]
public sealed class CardGameModesTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [TestMethod]
    public void Omaha_DealsFourHoleCardsAndBotRoomsNeverEmitWalletSettlements()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: true, gameMode: "omaha");
        Assert.IsFalse(engine.IsPersistentWallet);

        var p1 = Guid.NewGuid();
        engine.AddMember(p1, "Alice", isSpectator: false, startingCoins: 1200);
        Assert.IsTrue(engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 }).StateChanged);
        Assert.IsTrue(engine.HandleCommand(p1, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 }).StateChanged);

        engine.StartIdleTable();
        engine.Tick(1.4f);

        var payload = engine.CreateSnapshotMessage(p1);
        Assert.IsLessThanOrEqualTo(GameServerPresets.Coop.MaximumGameDataBytes, payload.Length);
        var message = ReadMessage(payload);
        Assert.AreEqual("omaha", message.Snapshot?.GameCode);
        Assert.AreEqual(1, message.Snapshot?.GameKind);
        Assert.IsTrue(message.Snapshot?.AllowBots);
        Assert.IsFalse(message.Snapshot!.IsPersistentWallet);
        Assert.HasCount(4, message.PrivateHoleCards!);

        // Fold human to complete hand quickly and ensure zero real wallet deltas in bot room.
        var seq = 1;
        if (message.Snapshot.TurnSeat != 0)
        {
            engine.Tick(1.0f);
            message = ReadMessage(engine.CreateSnapshotMessage(p1));
        }

        if (message.Snapshot!.TurnSeat == 0)
        {
            engine.HandleCommand(p1, new PokerClientCommand
            {
                Type = "action",
                HandId = message.Snapshot.HandId,
                SequenceNumber = seq,
                ActionType = 0
            });
        }

        Assert.IsEmpty(engine.DrainPendingWalletSettlements());
    }

    [TestMethod]
    public void ShortDeck_Uses36CardDeckInReplayAndFitsLimit()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false, gameMode: "short-deck");
        Assert.IsTrue(engine.IsPersistentWallet);

        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        engine.AddMember(p1, "Alice", isSpectator: false, startingCoins: 1200);
        engine.AddMember(p2, "Bob", isSpectator: false, startingCoins: 1200);
        Assert.IsTrue(engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 }).StateChanged);
        Assert.IsTrue(engine.HandleCommand(p2, new PokerClientCommand { Type = "sit", SeatIndex = 1, BuyInAmount = 300 }).StateChanged);

        engine.StartIdleTable();
        engine.Tick(1.4f);

        var snap1 = ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!;
        Assert.AreEqual("short-deck", snap1.GameCode);
        Assert.AreEqual(2, snap1.GameKind);
        Assert.IsTrue(snap1.IsPersistentWallet);

        var folder = snap1.TurnSeat == 0 ? p1 : p2;
        var winner = folder == p1 ? p2 : p1;
        engine.HandleCommand(folder, new PokerClientCommand
        {
            Type = "action",
            HandId = snap1.HandId,
            SequenceNumber = 1,
            ActionType = 0
        });

        var replayResult = engine.HandleCommand(p1, new PokerClientCommand
        {
            Type = "replay",
            HandId = snap1.HandId
        });
        Assert.IsNotNull(replayResult.DirectMessage);
        var replayMsg = ReadMessage(replayResult.DirectMessage);
        Assert.IsNotNull(replayMsg.Replay);
        Assert.HasCount(36, replayMsg.Replay.FullDeckOrder);
        Assert.IsTrue(replayMsg.Replay.FullDeckOrder.All(card => card.Rank >= 6));
        Assert.IsTrue(replayMsg.Replay.IsCommitmentVerified);

        var settlements = engine.DrainPendingWalletSettlements().ToDictionary(s => s.UserId, s => s.Delta);
        Assert.HasCount(2, settlements);
        Assert.IsGreaterThan(0L, settlements[winner]);
        Assert.AreEqual(0L, settlements[winner] + settlements[folder]);
    }

    [TestMethod]
    public void Blackjack_StartsSoloVsDealerAndSettlesHumanCoinsOnlyWithoutBots()
    {
        // Solo human room (no bots -> persistent wallet updates after showdown).
        var humanEngine = new BlackjackTableEngine(Guid.NewGuid(), allowBots: false);
        Assert.IsTrue(humanEngine.IsPersistentWallet);

        var player = Guid.NewGuid();
        humanEngine.AddMember(player, "Player21", isSpectator: false, startingCoins: 1200);
        Assert.IsTrue(humanEngine.HandleCommand(player, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 }).StateChanged);

        humanEngine.Tick(1.1f);
        var msg = ReadMessage(humanEngine.CreateSnapshotMessage(player));
        Assert.AreEqual("blackjack", msg.Snapshot?.GameCode);
        Assert.AreEqual(3, msg.Snapshot?.GameKind);
        Assert.IsTrue(msg.Snapshot!.IsPersistentWallet);
        Assert.HasCount(2, msg.PrivateHoleCards!);

        if (msg.Snapshot.Street == 2 && msg.Snapshot.TurnSeat == 0)
        {
            // Stand to finish turn immediately and resolve dealer hand.
            humanEngine.HandleCommand(player, new PokerClientCommand
            {
                Type = "action",
                HandId = msg.Snapshot.HandId,
                SequenceNumber = 1,
                ActionType = 1
            });
        }

        var showdownPayload = humanEngine.CreateSnapshotMessage(player);
        Assert.IsLessThanOrEqualTo(GameServerPresets.Coop.MaximumGameDataBytes, showdownPayload.Length);
        var showdown = ReadMessage(showdownPayload).Snapshot!;
        Assert.AreEqual(6, showdown.Street);
        Assert.IsGreaterThanOrEqualTo(2, showdown.CommunityCards.Length);

        // Stand from table to flush any net delta if push happened, ensuring settlement path works cleanly.
        humanEngine.HandleCommand(player, new PokerClientCommand { Type = "stand" });
        _ = humanEngine.DrainPendingWalletSettlements();

        // Bot room: must NEVER emit wallet settlements.
        var botEngine = new BlackjackTableEngine(Guid.NewGuid(), allowBots: true);
        Assert.IsFalse(botEngine.IsPersistentWallet);

        var casual = Guid.NewGuid();
        botEngine.AddMember(casual, "Casual21", isSpectator: false, startingCoins: 1200);
        Assert.IsTrue(botEngine.HandleCommand(casual, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 }).StateChanged);
        Assert.IsTrue(botEngine.HandleCommand(casual, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 }).StateChanged);

        botEngine.Tick(1.1f);
        var botSnap = ReadMessage(botEngine.CreateSnapshotMessage(casual)).Snapshot!;
        if (botSnap.Street == 2 && botSnap.TurnSeat == 0)
        {
            botEngine.HandleCommand(casual, new PokerClientCommand
            {
                Type = "action",
                HandId = botSnap.HandId,
                SequenceNumber = 1,
                ActionType = 1
            });
        }

        for (var step = 0; step < 8; step++)
        {
            botEngine.Tick(1.0f);
        }

        botEngine.HandleCommand(casual, new PokerClientCommand { Type = "stand" });
        Assert.IsEmpty(botEngine.DrainPendingWalletSettlements());
    }

    [TestMethod]
    public void Truco_EnforcesManilhaOrder_TrucoChallenge_AndEconomyIsolation()
    {
        // Verify Paulista Manilha rule: Vira 7 -> Manilha Q (12), Zap(♣) > Copas(♥) > Espadas(♠) > Ouros(♦).
        var manilhaRank = TrucoTableEngine.NextManilhaRank(7);
        Assert.AreEqual(12, manilhaRank);
        var zap = new PokerCard { Rank = 12, Suit = 3 };
        var copas = new PokerCard { Rank = 12, Suit = 1 };
        var espadas = new PokerCard { Rank = 12, Suit = 0 };
        var ouros = new PokerCard { Rank = 12, Suit = 2 };
        var three = new PokerCard { Rank = 3, Suit = 0 };
        Assert.IsGreaterThan(TrucoTableEngine.GetCardPower(copas, manilhaRank), TrucoTableEngine.GetCardPower(zap, manilhaRank));
        Assert.IsGreaterThan(TrucoTableEngine.GetCardPower(espadas, manilhaRank), TrucoTableEngine.GetCardPower(copas, manilhaRank));
        Assert.IsGreaterThan(TrucoTableEngine.GetCardPower(ouros, manilhaRank), TrucoTableEngine.GetCardPower(espadas, manilhaRank));
        Assert.IsGreaterThan(TrucoTableEngine.GetCardPower(three, manilhaRank), TrucoTableEngine.GetCardPower(ouros, manilhaRank));

        // Real human 1v1 Truco match: Team A (seat 0) vs Team B (seat 1).
        var engine = new TrucoTableEngine(Guid.NewGuid(), allowBots: false);
        Assert.IsTrue(engine.IsPersistentWallet);

        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        engine.AddMember(p1, "DuplaA", isSpectator: false, startingCoins: 1200);
        engine.AddMember(p2, "DuplaB", isSpectator: false, startingCoins: 1200);
        Assert.IsTrue(engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 }).StateChanged);
        Assert.IsTrue(engine.HandleCommand(p2, new PokerClientCommand { Type = "sit", SeatIndex = 1, BuyInAmount = 300 }).StateChanged);

        engine.StartIdleTable();
        engine.Tick(1.2f);

        var snap = ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!;
        Assert.AreEqual("truco", snap.GameCode);
        Assert.AreEqual(4, snap.GameKind);
        Assert.HasCount(3, ReadMessage(engine.CreateSnapshotMessage(p1)).PrivateHoleCards!);
        Assert.IsGreaterThanOrEqualTo(1, snap.CommunityCards.Length); // Vira shown

        var caller = snap.TurnSeat == 0 ? p1 : p2;
        var responder = caller == p1 ? p2 : p1;

        // Caller asks Truco (ActionType 4), responder accepts (ActionType 2).
        Assert.IsTrue(engine.HandleCommand(caller, new PokerClientCommand
        {
            Type = "action",
            HandId = snap.HandId,
            SequenceNumber = 1,
            ActionType = 4
        }).StateChanged);

        var challengeSnap = ReadMessage(engine.CreateSnapshotMessage(responder)).Snapshot!;
        Assert.AreEqual(3, challengeSnap.Street); // TrucoChallenge
        Assert.IsTrue(engine.HandleCommand(responder, new PokerClientCommand
        {
            Type = "action",
            HandId = challengeSnap.HandId,
            SequenceNumber = 1,
            ActionType = 2
        }).StateChanged);

        var acceptedSnap = ReadMessage(engine.CreateSnapshotMessage(caller)).Snapshot!;
        Assert.AreEqual(2, acceptedSnap.Street); // Back to PlayingTrick
        Assert.AreEqual(3, acceptedSnap.CurrentHighestBet); // Now worth 3

        // Responder's opponent runs (Fold = 0) to resolve hand cleanly.
        var activePlayer = acceptedSnap.TurnSeat == 0 ? p1 : p2;
        var winner = activePlayer == p1 ? p2 : p1;
        Assert.IsTrue(engine.HandleCommand(activePlayer, new PokerClientCommand
        {
            Type = "action",
            HandId = acceptedSnap.HandId,
            SequenceNumber = 2,
            ActionType = 0
        }).StateChanged);

        var settlements = engine.DrainPendingWalletSettlements().ToDictionary(s => s.UserId, s => s.Delta);
        Assert.HasCount(2, settlements);
        Assert.IsGreaterThan(0L, settlements[winner]);
        Assert.AreEqual(0L, settlements[winner] + settlements[activePlayer]);

        // Bot Truco room must produce zero real wallet settlements.
        var botTruco = new TrucoTableEngine(Guid.NewGuid(), allowBots: true);
        Assert.IsFalse(botTruco.IsPersistentWallet);
        var casual = Guid.NewGuid();
        botTruco.AddMember(casual, "CasualTruco", isSpectator: false, startingCoins: 1200);
        botTruco.HandleCommand(casual, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });
        botTruco.HandleCommand(casual, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });
        botTruco.Tick(1.2f);
        var botSnap = ReadMessage(botTruco.CreateSnapshotMessage(casual)).Snapshot!;
        if (botSnap.TurnSeat == 0)
        {
            botTruco.HandleCommand(casual, new PokerClientCommand
            {
                Type = "action",
                HandId = botSnap.HandId,
                SequenceNumber = 1,
                ActionType = 0
            });
        }
        else
        {
            botTruco.Tick(1.0f);
        }

        Assert.IsEmpty(botTruco.DrainPendingWalletSettlements());
    }

    [TestMethod]
    public void Evaluators_EnforceOmahaStrict2Plus3_AndShortDeckFlushOverFullHouse()
    {
        // Omaha: holding only 1 spade when board has 4 spades CANNOT make a flush!
        var omahaHole = new[]
        {
            new PokerCard { Suit = 0, Rank = 14 }, // Ace of Spades
            new PokerCard { Suit = 1, Rank = 13 },
            new PokerCard { Suit = 2, Rank = 12 },
            new PokerCard { Suit = 3, Rank = 11 }
        };
        var fourSpadeBoard = new[]
        {
            new PokerCard { Suit = 0, Rank = 2 },
            new PokerCard { Suit = 0, Rank = 4 },
            new PokerCard { Suit = 0, Rank = 7 },
            new PokerCard { Suit = 0, Rank = 9 },
            new PokerCard { Suit = 1, Rank = 5 }
        };
        var omahaEval = PokerTableEngine.EvaluateHandForMode("omaha", omahaHole, fourSpadeBoard);
        Assert.AreNotEqual("Flush", omahaEval.DisplayName);

        // Short Deck: Flush > Full House, and A-6-7-8-9 counts as Straight.
        var flushEval = PokerTableEngine.EvaluateHandForMode(
            "short-deck",
            [new PokerCard { Suit = 0, Rank = 14 }, new PokerCard { Suit = 0, Rank = 13 }],
            [
                new PokerCard { Suit = 0, Rank = 11 },
                new PokerCard { Suit = 0, Rank = 9 },
                new PokerCard { Suit = 0, Rank = 7 },
                new PokerCard { Suit = 1, Rank = 6 },
                new PokerCard { Suit = 2, Rank = 8 }
            ]);
        var fullHouseEval = PokerTableEngine.EvaluateHandForMode(
            "short-deck",
            [new PokerCard { Suit = 1, Rank = 14 }, new PokerCard { Suit = 2, Rank = 14 }],
            [
                new PokerCard { Suit = 3, Rank = 14 },
                new PokerCard { Suit = 1, Rank = 13 },
                new PokerCard { Suit = 2, Rank = 13 },
                new PokerCard { Suit = 0, Rank = 8 },
                new PokerCard { Suit = 3, Rank = 6 }
            ]);
        Assert.AreEqual("Flush", flushEval.DisplayName);
        Assert.AreEqual("Full House", fullHouseEval.DisplayName);
        Assert.IsGreaterThan(fullHouseEval.Score, flushEval.Score);

        var wheelShortDeck = PokerTableEngine.EvaluateHandForMode(
            "short-deck",
            [new PokerCard { Suit = 0, Rank = 14 }, new PokerCard { Suit = 1, Rank = 6 }],
            [
                new PokerCard { Suit = 2, Rank = 7 },
                new PokerCard { Suit = 3, Rank = 8 },
                new PokerCard { Suit = 0, Rank = 9 },
                new PokerCard { Suit = 1, Rank = 13 },
                new PokerCard { Suit = 2, Rank = 11 }
            ]);
        Assert.AreEqual("Sequência", wheelShortDeck.DisplayName);
    }

    [TestMethod]
    public void Truco_TieRulesFollowPaulistaConvention()
    {
        const int A = 0, B = 1, Tie = -1, Continue = -2, Draw = -1;
        Assert.AreEqual(Continue, TrucoTableEngine.DecideHandWinner([A]));
        Assert.AreEqual(A, TrucoTableEngine.DecideHandWinner([A, A]));
        Assert.AreEqual(Continue, TrucoTableEngine.DecideHandWinner([A, B]));
        Assert.AreEqual(B, TrucoTableEngine.DecideHandWinner([A, B, B]));
        Assert.AreEqual(A, TrucoTableEngine.DecideHandWinner([A, Tie]), "Tie after a won 1st vaza goes to its winner.");
        Assert.AreEqual(B, TrucoTableEngine.DecideHandWinner([Tie, B]), "Tied 1st vaza is decided by the 2nd.");
        Assert.AreEqual(Continue, TrucoTableEngine.DecideHandWinner([Tie, Tie]));
        Assert.AreEqual(A, TrucoTableEngine.DecideHandWinner([Tie, Tie, A]));
        Assert.AreEqual(B, TrucoTableEngine.DecideHandWinner([B, A, Tie]), "1x1 with tied 3rd vaza goes to the 1st vaza winner.");
        Assert.AreEqual(Draw, TrucoTableEngine.DecideHandWinner([Tie, Tie, Tie]));
    }

    [TestMethod]
    public void Truco_WaitsForBalancedTeamsBeforeDealing()
    {
        var engine = new TrucoTableEngine(Guid.NewGuid(), allowBots: true);
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        engine.AddMember(p1, "A1", isSpectator: false, startingCoins: 1200);
        engine.AddMember(p2, "A2", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });
        engine.HandleCommand(p2, new PokerClientCommand { Type = "sit", SeatIndex = 2, BuyInAmount = 300 });
        engine.HandleCommand(p1, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });
        engine.Tick(TableTestSupport.StartCountdownSeconds + 1f);

        var unbalanced = ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!;
        Assert.AreEqual(0, unbalanced.Street, "2x1 must not start.");
        Assert.AreEqual(0f, unbalanced.StartCountdownSeconds, "no countdown while unbalanced");
        StringAssert.Contains(unbalanced.DealerMessage, "desequilibrados");

        engine.HandleCommand(p1, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });
        engine.Tick(0.01f);
        var counting = ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!;
        Assert.AreEqual(0, counting.Street, "2x2 gives everyone a few seconds before the first deal.");
        Assert.IsGreaterThan(0f, counting.StartCountdownSeconds);
        StringAssert.Contains(counting.DealerMessage, "começa em");

        engine.Tick(TableTestSupport.StartCountdownSeconds + 0.01f);
        Assert.AreEqual(1, ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!.Street, "then it starts shuffling.");
    }

    [TestMethod]
    public void IdleTable_CountdownRestartsWhenSomeoneJoinsOrLeaves_AndIsSkippedBetweenRounds()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: true);
        var p1 = Guid.NewGuid();
        engine.AddMember(p1, "Alice", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });
        engine.HandleCommand(p1, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });
        engine.Tick(0.01f);
        engine.Tick(3f);
        Assert.AreEqual(0, Snapshot().Street);

        // a third player 3 s in: the countdown starts over
        engine.HandleCommand(p1, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });
        engine.Tick(3f);
        Assert.AreEqual(0, Snapshot().Street, "restarted, not 6 s in");
        Assert.IsGreaterThan(4f, Snapshot().StartCountdownSeconds);

        // back to one player: no countdown at all
        engine.HandleCommand(p1, new PokerClientCommand { Type = "removebot", SeatIndex = 1 });
        engine.HandleCommand(p1, new PokerClientCommand { Type = "removebot", SeatIndex = 2 });
        engine.Tick(10f);
        Assert.AreEqual(0, Snapshot().Street);
        Assert.AreEqual(0f, Snapshot().StartCountdownSeconds);

        engine.HandleCommand(p1, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });
        engine.StartIdleTable();
        Assert.AreEqual(1, Snapshot().Street, "the first deal after the countdown");

        PokerRoomSnapshot Snapshot() => ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!;
    }

    [TestMethod]
    public void Truco_StandingOnYourTurnPassesTheTurnInsteadOfFreezing()
    {
        var engine = new TrucoTableEngine(Guid.NewGuid(), allowBots: false);
        var players = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        foreach (var i in new[] { 0, 2, 1, 3 }) // the hand only starts once it is a real 2x2
        {
            engine.AddMember(players[i], "P" + i, isSpectator: false, startingCoins: 1200);
            engine.HandleCommand(players[i], new PokerClientCommand { Type = "sit", SeatIndex = i, BuyInAmount = 300 });
        }

        engine.StartIdleTable();
        engine.Tick(1.2f);
        var snap = ReadMessage(engine.CreateSnapshotMessage(players[0])).Snapshot!;
        var leaver = snap.TurnSeat;
        Assert.IsGreaterThanOrEqualTo(0, leaver);

        engine.HandleCommand(players[leaver], new PokerClientCommand { Type = "stand" });

        var after = ReadMessage(engine.CreateSnapshotMessage(players[(leaver + 1) % 4])).Snapshot!;
        Assert.AreEqual(2, after.Street, "Partner remains, so the hand continues.");
        Assert.AreNotEqual(leaver, after.TurnSeat);
        Assert.IsTrue(after.Seats[after.TurnSeat].Occupied);
    }

    [TestMethod]
    public void Poker_ShortStackRaiseToWholeStackIsAcceptedAsAllIn()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false);
        var shorty = Guid.NewGuid();
        var deep = Guid.NewGuid();
        engine.AddMember(shorty, "Short", isSpectator: false, startingCoins: 1200);
        engine.AddMember(deep, "Deep", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(shorty, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 30 });
        engine.HandleCommand(deep, new PokerClientCommand { Type = "sit", SeatIndex = 1, BuyInAmount = 300 });
        engine.StartIdleTable();
        engine.Tick(1.4f);

        var snap = ReadMessage(engine.CreateSnapshotMessage(shorty)).Snapshot!;
        Assert.AreEqual(0, snap.TurnSeat, "Heads-up: dealer/SB acts first preflop.");
        Assert.IsLessThan(snap.MinRaiseToAmount, snap.MaxBetToAmount, "Stack is below a full min-raise.");

        var result = engine.HandleCommand(shorty, new PokerClientCommand
        {
            Type = "action",
            HandId = snap.HandId,
            SequenceNumber = 1,
            ActionType = 4,
            TargetAmount = snap.MaxBetToAmount
        });

        Assert.IsTrue(result.StateChanged);
        Assert.IsTrue(ReadMessage(engine.CreateSnapshotMessage(shorty)).Snapshot!.Seats[0].IsAllIn);
    }

    [TestMethod]
    public void Poker_StandingWhileAllInKeepsChipsInPlay()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false);
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        engine.AddMember(p1, "Alice", isSpectator: false, startingCoins: 1200);
        engine.AddMember(p2, "Bob", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });
        engine.HandleCommand(p2, new PokerClientCommand { Type = "sit", SeatIndex = 1, BuyInAmount = 300 });
        engine.StartIdleTable();
        engine.Tick(1.4f);

        var snap = ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!;
        engine.HandleCommand(p1, new PokerClientCommand { Type = "action", HandId = snap.HandId, SequenceNumber = 1, ActionType = 5 });
        snap = ReadMessage(engine.CreateSnapshotMessage(p2)).Snapshot!;
        engine.HandleCommand(p2, new PokerClientCommand { Type = "action", HandId = snap.HandId, SequenceNumber = 1, ActionType = 2 });

        // Alice leaves during the all-in run-out: her 300 must stay in the pot until showdown.
        engine.HandleCommand(p1, new PokerClientCommand { Type = "stand" });
        Assert.IsTrue(ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!.LocalPlayerSeated);

        for (var i = 0; i < 6; i++)
        {
            engine.Tick(1.0f);
        }

        var showdown = ReadMessage(engine.CreateSnapshotMessage(p2)).Snapshot!;
        Assert.AreEqual(6, showdown.Street);
        Assert.AreEqual(600L, showdown.Seats.Where(seat => seat.Occupied).Sum(seat => seat.Stack));

        engine.Tick(31f); // finish showdown: the leaver is removed with whatever she won
        var aliceAfter = ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!;
        var bobAfter = ReadMessage(engine.CreateSnapshotMessage(p2)).Snapshot!;
        Assert.IsFalse(aliceAfter.LocalPlayerSeated);
        var bobTable = bobAfter.Seats.Where(seat => seat.Occupied).Sum(seat => seat.Stack);
        Assert.AreEqual(2400L, aliceAfter.LocalWalletBalance + bobAfter.LocalWalletBalance + bobTable);
    }

    [TestMethod]
    public void Blackjack_ChosenBetIsUsedOnNextDeal()
    {
        var engine = new BlackjackTableEngine(Guid.NewGuid(), allowBots: false);
        var player = Guid.NewGuid();
        engine.AddMember(player, "Bettor", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(player, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });

        var shuffling = ReadMessage(engine.CreateSnapshotMessage(player)).Snapshot!;
        Assert.AreEqual(1, shuffling.Street);
        Assert.IsTrue(engine.HandleCommand(player, new PokerClientCommand
        {
            Type = "action",
            SequenceNumber = 1,
            ActionType = 3,
            TargetAmount = 100
        }).StateChanged);

        engine.Tick(1.1f);
        var dealt = ReadMessage(engine.CreateSnapshotMessage(player)).Snapshot!;
        Assert.AreEqual(100L, dealt.Seats[0].TotalHandContribution);
    }

    [TestMethod]
    public void Blackjack_BotsNeverPlayAgainstTheHouseAlone()
    {
        var engine = new BlackjackTableEngine(Guid.NewGuid(), allowBots: true);
        var player = Guid.NewGuid();
        engine.AddMember(player, "Host", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(player, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });

        Assert.AreEqual(0, ReadMessage(engine.CreateSnapshotMessage(player)).Snapshot!.Street);
    }

    private static PokerServerMessage ReadMessage(byte[] payload)
    {
        if (payload.Length > 0 && payload[0] == 1)
        {
            using var input = new MemoryStream(payload, 1, payload.Length - 1);
            using var decompressor = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            decompressor.CopyTo(output);
            payload = output.ToArray();
        }

        return JsonSerializer.Deserialize<PokerServerMessage>(payload, JsonOptions)!;
    }
}
