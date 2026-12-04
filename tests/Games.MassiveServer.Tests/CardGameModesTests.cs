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
