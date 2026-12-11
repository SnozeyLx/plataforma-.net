using System.Text.Json;
using System.IO.Compression;
using Games.MassiveServer.Hosting;
using Games.MassiveServer.Services;

namespace Games.MassiveServer.Tests;

[TestClass]
public sealed class PokerTableEngineTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [TestMethod]
    public void AddMemberAndStartHand_SendsHoleCardsOnlyToTheirOwner()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false);
        var firstPlayer = Guid.NewGuid();
        var secondPlayer = Guid.NewGuid();
        var spectator = Guid.NewGuid();
        var players = new[] { firstPlayer, secondPlayer }
            .Concat(Enumerable.Range(0, 7).Select(_ => Guid.NewGuid()))
            .ToArray();
        engine.AddMember(firstPlayer, "First", isSpectator: false);
        engine.AddMember(secondPlayer, "Second", isSpectator: false);
        for (var i = 2; i < players.Length; i++)
        {
            engine.AddMember(players[i], "Player " + i, isSpectator: false);
        }
        engine.AddMember(spectator, "Observer", isSpectator: true);

        for (var i = 0; i < players.Length; i++)
        {
            Assert.IsTrue(engine.HandleCommand(players[i], new PokerClientCommand
            {
                Type = "sit",
                SeatIndex = i,
                BuyInAmount = 300
            }).StateChanged);
        }

        engine.StartIdleTable();
        engine.Tick(1.3f);

        var firstPayload = engine.CreateSnapshotMessage(firstPlayer);
        Assert.IsLessThanOrEqualTo(
            GameServerPresets.Coop.MaximumGameDataBytes,
            firstPayload.Length,
            "Poker snapshots must fit the Coop server's game-data limit.");
        var firstMessage = ReadMessage(firstPayload);
        var secondMessage = ReadMessage(engine.CreateSnapshotMessage(secondPlayer));
        var spectatorMessage = ReadMessage(engine.CreateSnapshotMessage(spectator));
        Assert.AreEqual(2, firstMessage.PrivateHoleCards?.Length);
        Assert.AreEqual(2, secondMessage.PrivateHoleCards?.Length);
        Assert.AreNotEqual(
            string.Join(',', firstMessage.PrivateHoleCards!.Select(card => card.DeckIndex)),
            string.Join(',', secondMessage.PrivateHoleCards!.Select(card => card.DeckIndex)));
        Assert.AreEqual(0, spectatorMessage.PrivateHoleCards?.Length);
        Assert.AreEqual(2, firstMessage.Snapshot?.Street);
        Assert.IsFalse(firstMessage.Snapshot!.Seats.Any(seat => seat.RevealedCards.Length > 0));
        Assert.AreEqual(1, spectatorMessage.Snapshot?.SpectatorCount);
        Assert.AreEqual(9, spectatorMessage.Snapshot?.Seats.Length);

        PokerRoomSnapshot currentSnapshot = firstMessage.Snapshot;
        while (currentSnapshot.Street != 6)
        {
            Guid actor = players[currentSnapshot.TurnSeat];
            var fold = engine.HandleCommand(actor, new PokerClientCommand
            {
                Type = "action",
                HandId = currentSnapshot.HandId,
                SequenceNumber = 1,
                ActionType = 0
            });
            Assert.IsTrue(fold.StateChanged);
            currentSnapshot = ReadMessage(engine.CreateSnapshotMessage(firstPlayer)).Snapshot!;
        }

        var showdownMessage = ReadMessage(engine.CreateSnapshotMessage(firstPlayer));
        Assert.IsTrue(showdownMessage.Snapshot!.LocalCanToggleReveal);
        Assert.IsFalse(showdownMessage.Snapshot.LocalCardsRevealed);
        Assert.IsTrue(showdownMessage.Snapshot.Seats.All(seat => seat.RevealedCards.Length == 0));
        Assert.IsTrue(showdownMessage.Snapshot.RoundStats.All(stat => stat.RevealedCards.Length == 0));

        Assert.IsTrue(engine.HandleCommand(firstPlayer, new PokerClientCommand
        {
            Type = "toggle-reveal",
            Reveal = true
        }).StateChanged);
        var revealedMessage = ReadMessage(engine.CreateSnapshotMessage(firstPlayer));
        Assert.IsTrue(revealedMessage.Snapshot!.LocalCardsRevealed);
        Assert.HasCount(
            2,
            revealedMessage.Snapshot.Seats.Single(seat => seat.IsLocalPlayer).RevealedCards);
        var spectatorShowdown = ReadMessage(engine.CreateSnapshotMessage(spectator));
        Assert.IsTrue(spectatorShowdown.Snapshot!.Seats.All(seat => seat.RevealedCards.Length == 0));
        Assert.IsTrue(spectatorShowdown.Snapshot.RoundStats.All(stat => stat.RevealedCards.Length == 0));

        var replay = engine.HandleCommand(firstPlayer, new PokerClientCommand
        {
            Type = "replay",
            HandId = currentSnapshot.HandId
        });
        Assert.IsNotNull(replay.DirectMessage);
        Assert.IsLessThanOrEqualTo(
            GameServerPresets.Coop.MaximumGameDataBytes,
            replay.DirectMessage!.Length,
            "Poker replays must fit the Coop server's game-data limit.");
        var replayMessage = ReadMessage(replay.DirectMessage);
        Assert.AreEqual(52, replayMessage.Replay?.FullDeckOrder.Length);
        Assert.IsTrue(replayMessage.Replay?.IsCommitmentVerified);
    }

    [TestMethod]
    public void Showdown_RevealsContestingHandsWithoutOfferingRevealToggle()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false);
        var players = Enumerable.Range(0, 2).Select(_ => Guid.NewGuid()).ToArray();
        for (var i = 0; i < players.Length; i++)
        {
            engine.AddMember(players[i], "Player " + i, isSpectator: false);
            engine.HandleCommand(players[i], new PokerClientCommand
            {
                Type = "sit",
                SeatIndex = i,
                BuyInAmount = 300
            });
        }

        engine.StartIdleTable();
        engine.Tick(1.3f);
        var sequences = players.ToDictionary(player => player, _ => 0);
        var snapshot = ReadMessage(engine.CreateSnapshotMessage(players[0])).Snapshot!;
        for (var step = 0; step < 100 && snapshot.Street != 6; step++)
        {
            var actor = players[snapshot.TurnSeat];
            var actorSnapshot = ReadMessage(engine.CreateSnapshotMessage(actor)).Snapshot!;
            var actionType = actorSnapshot.CallAmountNeeded > 0 ? 2 : 1;

            var result = engine.HandleCommand(actor, new PokerClientCommand
            {
                Type = "action",
                HandId = snapshot.HandId,
                SequenceNumber = ++sequences[actor],
                ActionType = actionType,
                TargetAmount = actorSnapshot.CallAmountNeeded
            });
            Assert.IsTrue(result.StateChanged);
            snapshot = ReadMessage(engine.CreateSnapshotMessage(players[0])).Snapshot!;
        }

        Assert.AreEqual(6, snapshot.Street);
        var showdownView = ReadMessage(engine.CreateSnapshotMessage(players[0])).Snapshot!;
        Assert.IsFalse(showdownView.LocalCanToggleReveal);
        Assert.IsTrue(showdownView.LocalCardsRevealed);
        Assert.IsTrue(showdownView.Seats
            .Where(seat => seat.Occupied)
            .All(seat => seat.RevealedCards.Length == 2));
    }

    [TestMethod]
    public void HandleCommand_RejectsSpectatorMutationAndOutOfTurnActions()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: true);
        var player = Guid.NewGuid();
        var otherPlayer = Guid.NewGuid();
        var spectator = Guid.NewGuid();
        engine.AddMember(player, "Player", isSpectator: false);
        engine.AddMember(otherPlayer, "Other", isSpectator: false);
        engine.AddMember(spectator, "Observer", isSpectator: true);
        engine.HandleCommand(player, new PokerClientCommand { Type = "sit", BuyInAmount = 300 });
        engine.HandleCommand(otherPlayer, new PokerClientCommand { Type = "sit", BuyInAmount = 300 });

        var spectatorResult = engine.HandleCommand(spectator, new PokerClientCommand
        {
            Type = "addBot",
            BuyInAmount = 300
        });
        var notTurnResult = engine.HandleCommand(otherPlayer, new PokerClientCommand
        {
            Type = "action",
            HandId = "hand-0001",
            SequenceNumber = 1,
            ActionType = 1
        });

        Assert.IsFalse(spectatorResult.StateChanged);
        Assert.AreEqual("status", ReadMessage(spectatorResult.DirectMessage!).Type);
        Assert.IsFalse(notTurnResult.StateChanged);
        Assert.AreEqual("status", ReadMessage(notTurnResult.DirectMessage!).Type);
    }

    [TestMethod]
    public void HandleCommand_RejectsCheckWhenBetIsDue_AndAcceptsLegalCall()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false);
        var player = Guid.NewGuid();
        var otherPlayer = Guid.NewGuid();
        engine.AddMember(player, "Player", isSpectator: false);
        engine.AddMember(otherPlayer, "Other", isSpectator: false);
        engine.HandleCommand(player, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });
        engine.HandleCommand(otherPlayer, new PokerClientCommand { Type = "sit", SeatIndex = 1, BuyInAmount = 300 });
        engine.StartIdleTable();
        engine.Tick(1.3f);

        var activeSnapshot = ReadMessage(engine.CreateSnapshotMessage(player)).Snapshot!;
        var activeSeat = activeSnapshot.TurnSeat == 0 ? player : otherPlayer;
        var invalidCheck = engine.HandleCommand(activeSeat, new PokerClientCommand
        {
            Type = "action",
            HandId = activeSnapshot.HandId,
            SequenceNumber = 1,
            ActionType = 1
        });
        Assert.IsFalse(invalidCheck.StateChanged);
        Assert.AreEqual("status", ReadMessage(invalidCheck.DirectMessage!).Type);

        var call = engine.HandleCommand(activeSeat, new PokerClientCommand
        {
            Type = "action",
            HandId = activeSnapshot.HandId,
            SequenceNumber = 1,
            ActionType = 2,
            TargetAmount = activeSnapshot.CallAmountNeeded
        });
        Assert.IsTrue(call.StateChanged);
        Assert.IsNull(call.DirectMessage);
    }

    [TestMethod]
    public void HandleCommand_AcceptsCheckWhenNoBetIsDue()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false);
        var players = new[] { Guid.NewGuid(), Guid.NewGuid() };
        for (var i = 0; i < players.Length; i++)
        {
            engine.AddMember(players[i], "Player " + i, isSpectator: false);
            engine.HandleCommand(players[i], new PokerClientCommand
            {
                Type = "sit",
                SeatIndex = i,
                BuyInAmount = 300
            });
        }

        engine.StartIdleTable();
        engine.Tick(1.3f);
        var firstTurn = ReadMessage(engine.CreateSnapshotMessage(players[0])).Snapshot!;
        var firstActor = players[firstTurn.TurnSeat];
        var firstActorTurn = ReadMessage(engine.CreateSnapshotMessage(firstActor)).Snapshot!;
        Assert.IsGreaterThan(0L, firstActorTurn.CallAmountNeeded);
        var call = engine.HandleCommand(firstActor, new PokerClientCommand
        {
            Type = "action",
            HandId = firstActorTurn.HandId,
            SequenceNumber = 1,
            ActionType = 2,
            TargetAmount = firstActorTurn.CallAmountNeeded
        });
        Assert.IsTrue(call.StateChanged);

        var secondActor = players[1 - firstTurn.TurnSeat];
        var secondTurn = ReadMessage(engine.CreateSnapshotMessage(secondActor)).Snapshot!;
        Assert.AreEqual(0L, secondTurn.CallAmountNeeded);
        Assert.IsTrue(secondTurn.CanCheck);

        var check = engine.HandleCommand(secondActor, new PokerClientCommand
        {
            Type = "action",
            HandId = secondTurn.HandId,
            SequenceNumber = 1,
            ActionType = 1
        });

        Assert.IsTrue(check.StateChanged);
        Assert.IsNull(check.DirectMessage);
        Assert.AreEqual(3, ReadMessage(engine.CreateSnapshotMessage(players[0])).Snapshot!.Street);
    }

    [TestMethod]
    public void BotTurn_WithNoBetDueChecksAndAdvancesToFlop()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: true);
        var player = Guid.NewGuid();
        engine.AddMember(player, "Player", isSpectator: false);
        engine.HandleCommand(player, new PokerClientCommand
        {
            Type = "sit",
            SeatIndex = 0,
            BuyInAmount = 300
        });
        engine.HandleCommand(player, new PokerClientCommand
        {
            Type = "addBot",
            BuyInAmount = 300
        });
        engine.StartIdleTable();
        engine.Tick(1.3f);

        var preflop = ReadMessage(engine.CreateSnapshotMessage(player)).Snapshot!;
        Assert.AreEqual(0, preflop.TurnSeat);
        Assert.IsGreaterThan(0L, preflop.CallAmountNeeded);
        var call = engine.HandleCommand(player, new PokerClientCommand
        {
            Type = "action",
            HandId = preflop.HandId,
            SequenceNumber = 1,
            ActionType = 2,
            TargetAmount = preflop.CallAmountNeeded
        });
        Assert.IsTrue(call.StateChanged);

        engine.Tick(1f);

        var afterBot = ReadMessage(engine.CreateSnapshotMessage(player)).Snapshot!;
        Assert.AreEqual(3, afterBot.Street);
        Assert.AreEqual("Bot Check", afterBot.Seats.Single(seat => seat.IsBot).LastActionLabel);
    }

    [TestMethod]
    public void Sit_PreservesChosenAvatarAndVictoryAnimIdsRegardlessOfSeat()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false);
        var playerId = Guid.NewGuid();
        engine.AddMember(playerId, "Richard", isSpectator: false);

        var sitResult = engine.HandleCommand(playerId, new PokerClientCommand
        {
            Type = "sit",
            SeatIndex = 5,
            BuyInAmount = 300,
            DisplayName = "RichardVIP",
            AvatarId = "avatar_04_emma",
            VictoryAnimId = "victory_dance"
        });
        Assert.IsTrue(sitResult.StateChanged);

        var snapshot = ReadMessage(engine.CreateSnapshotMessage(playerId)).Snapshot!;
        var seat5 = snapshot.Seats[5];
        Assert.IsTrue(seat5.Occupied);
        Assert.AreEqual("Richard", seat5.DisplayName, "The seat name comes from the account, not from the client.");
        Assert.AreEqual("avatar_04_emma", seat5.AvatarId);
        Assert.AreEqual("victory_dance", seat5.VictoryAnimId);
    }

    [TestMethod]
    public void BotRoom_LoadsRealStartingCoins_WithoutEmittingWalletSettlements()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: true);
        var playerId = Guid.NewGuid();
        engine.AddMember(playerId, "Richard", isSpectator: false, startingCoins: 5000);

        engine.HandleCommand(playerId, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });
        engine.HandleCommand(playerId, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });
        engine.Tick(1.3f);

        var snapshot = ReadMessage(engine.CreateSnapshotMessage(playerId)).Snapshot!;
        Assert.IsTrue(snapshot.AllowBots);
        Assert.IsFalse(snapshot.IsPersistentWallet);
        Assert.AreEqual(0L, snapshot.LocalWalletBalance);
        Assert.AreEqual(5000L, snapshot.Seats[0].Stack);

        // Player folds to bot: table chips change, but bot rooms never emit persistent wallet settlements.
        if (snapshot.TurnSeat == 0)
        {
            engine.HandleCommand(playerId, new PokerClientCommand
            {
                Type = "action",
                HandId = snapshot.HandId,
                SequenceNumber = 1,
                ActionType = 0
            });
        }
        else
        {
            engine.Tick(1.0f);
            var afterBot = ReadMessage(engine.CreateSnapshotMessage(playerId)).Snapshot!;
            if (afterBot.TurnSeat == 0)
            {
                engine.HandleCommand(playerId, new PokerClientCommand
                {
                    Type = "action",
                    HandId = afterBot.HandId,
                    SequenceNumber = 1,
                    ActionType = 0
                });
            }
        }

        Assert.IsEmpty(engine.DrainPendingWalletSettlements());
    }

    [TestMethod]
    public void PvpRoom_EmitsExactNetWalletSettlementsAfterHandSettles()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false);
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        engine.AddMember(p1, "P1", isSpectator: false, startingCoins: 5000);
        engine.AddMember(p2, "P2", isSpectator: false, startingCoins: 2500);

        engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });
        engine.HandleCommand(p2, new PokerClientCommand { Type = "sit", SeatIndex = 1, BuyInAmount = 300 });
        engine.StartIdleTable();
        engine.Tick(1.3f);

        var snap = ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!;
        Assert.IsFalse(snap.AllowBots);
        Assert.IsTrue(snap.IsPersistentWallet);

        var folder = snap.TurnSeat == 0 ? p1 : p2;
        var winner = folder == p1 ? p2 : p1;
        engine.HandleCommand(folder, new PokerClientCommand
        {
            Type = "action",
            HandId = snap.HandId,
            SequenceNumber = 1,
            ActionType = 0
        });

        var settlements = engine.DrainPendingWalletSettlements().ToDictionary(s => s.UserId, s => s.Delta);
        Assert.HasCount(2, settlements);
        Assert.IsGreaterThan(0L, settlements[winner]);
        Assert.IsLessThan(0L, settlements[folder]);
        Assert.AreEqual(0L, settlements[winner] + settlements[folder]);
        Assert.IsEmpty(engine.DrainPendingWalletSettlements());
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
