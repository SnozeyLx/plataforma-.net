using System.IO.Compression;
using System.Text.Json;
using Games.MassiveServer.Hosting;
using Games.MassiveServer.Services;

namespace Games.MassiveServer.Tests;

[TestClass]
public sealed class UltimaTableEngineTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [TestMethod]
    public void Deck_Has108CardsWithTheExpectedMix()
    {
        var deck = UltimaTableEngine.CreateDeck();

        Assert.HasCount(108, deck);
        Assert.HasCount(108, deck.Select(card => card.DeckIndex).Distinct().ToArray());
        Assert.AreEqual(4, deck.Count(card => card.Rank == 0));
        Assert.AreEqual(8, deck.Count(card => card.Rank == 7));
        Assert.AreEqual(8, deck.Count(card => card.Rank == UltimaTableEngine.RankDrawTwo));
        Assert.AreEqual(4, deck.Count(card => card.Rank == UltimaTableEngine.RankWild));
        Assert.AreEqual(4, deck.Count(card => card.Rank == UltimaTableEngine.RankWildDrawFour));
        Assert.IsTrue(deck.Where(UltimaTableEngine.IsWild).All(card => card.Rank >= UltimaTableEngine.RankWild));
    }

    [TestMethod]
    public void CanPlayOn_MatchesColourValueOrWild()
    {
        var redFive = new PokerCard { Suit = 0, Rank = 5 };
        Assert.IsTrue(UltimaTableEngine.CanPlayOn(new PokerCard { Suit = 0, Rank = 9 }, redFive, 0), "same colour");
        Assert.IsTrue(UltimaTableEngine.CanPlayOn(new PokerCard { Suit = 3, Rank = 5 }, redFive, 0), "same value");
        Assert.IsFalse(UltimaTableEngine.CanPlayOn(new PokerCard { Suit = 3, Rank = 6 }, redFive, 0));
        Assert.IsTrue(UltimaTableEngine.CanPlayOn(new PokerCard { Suit = 4, Rank = UltimaTableEngine.RankWild }, redFive, 0));

        // After a wild the chosen colour counts, not the wild card's own "colour".
        var wild = new PokerCard { Suit = 4, Rank = UltimaTableEngine.RankWild };
        Assert.IsTrue(UltimaTableEngine.CanPlayOn(new PokerCard { Suit = 2, Rank = 1 }, wild, 2));
        Assert.IsFalse(UltimaTableEngine.CanPlayOn(new PokerCard { Suit = 1, Rank = 1 }, wild, 2));
    }

    [TestMethod]
    public void Round_DealsSevenCards_CollectsTheStake_AndEnforcesTurnsAndLegalMoves()
    {
        var engine = new UltimaTableEngine(Guid.NewGuid(), allowBots: false, roundStake: 50);
        var alice = Guid.NewGuid();
        var bruno = Guid.NewGuid();
        engine.AddMember(alice, "Alice", isSpectator: false, startingCoins: 2000);
        engine.AddMember(bruno, "Bruno", isSpectator: false, startingCoins: 2000);
        Assert.IsTrue(engine.HandleCommand(alice, new PokerClientCommand { Type = "sit", SeatIndex = 0 }).StateChanged);
        Assert.IsTrue(engine.HandleCommand(bruno, new PokerClientCommand { Type = "sit", SeatIndex = 1 }).StateChanged);
        engine.StartIdleTable();
        engine.Tick(1.3f);

        var payload = engine.CreateSnapshotMessage(alice);
        Assert.IsLessThanOrEqualTo(GameServerPresets.Coop.MaximumGameDataBytes, payload.Length);
        var message = ReadMessage(payload);
        var snap = message.Snapshot!;
        Assert.AreEqual("ultima", snap.GameCode);
        Assert.AreEqual(5, snap.GameKind);
        Assert.AreEqual(2, snap.Street, "playing");
        Assert.AreEqual(50, snap.RoundStake);
        Assert.AreEqual(100, snap.PotTotal);
        Assert.HasCount(7, message.PrivateHoleCards!);
        Assert.HasCount(1, snap.CommunityCards);
        Assert.IsLessThanOrEqualTo(9, snap.CommunityCards[0].Rank, "the first discard is always a number");
        Assert.AreEqual(snap.CommunityCards[0].Suit, snap.ActiveColor);
        Assert.AreEqual(108 - 14 - 1, snap.DrawPileCount);

        var turnId = snap.TurnSeat == 0 ? alice : bruno;
        var otherId = turnId == alice ? bruno : alice;
        var other = ReadMessage(engine.CreateSnapshotMessage(otherId));
        Assert.IsEmpty(other.Snapshot!.LocalPlayableCardIndices, "only the player in turn gets playable cards");
        Assert.IsFalse(engine.HandleCommand(otherId, new PokerClientCommand { Type = "action", SequenceNumber = 1, ActionType = 0 }).StateChanged);

        var mine = ReadMessage(engine.CreateSnapshotMessage(turnId));
        var hand = mine.PrivateHoleCards!;
        var top = mine.Snapshot!.CommunityCards[^1];
        var illegal = Enumerable.Range(0, hand.Length).FirstOrDefault(i => !UltimaTableEngine.CanPlayOn(hand[i], top, mine.Snapshot.ActiveColor), -1);
        if (illegal >= 0)
        {
            Assert.IsFalse(engine.HandleCommand(turnId, new PokerClientCommand { Type = "action", SequenceNumber = 1, ActionType = 1, TargetAmount = illegal }).StateChanged);
        }

        CollectionAssert.AreEquivalent(
            Enumerable.Range(0, hand.Length).Where(i => UltimaTableEngine.CanPlayOn(hand[i], top, mine.Snapshot.ActiveColor)).ToArray(),
            mine.Snapshot.LocalPlayableCardIndices);

        if (mine.Snapshot.LocalPlayableCardIndices.Length > 0)
        {
            var index = mine.Snapshot.LocalPlayableCardIndices[0];
            var played = hand[index];
            Assert.IsTrue(engine.HandleCommand(turnId, new PokerClientCommand
            {
                Type = "action",
                SequenceNumber = 2,
                ActionType = 1,
                TargetAmount = index + 2 * UltimaTableEngine.ColorMultiplier
            }).StateChanged);
            var after = ReadMessage(engine.CreateSnapshotMessage(turnId)).Snapshot!;
            Assert.AreEqual(played.Rank, after.CommunityCards[^1].Rank);
            Assert.AreEqual(UltimaTableEngine.IsWild(played) ? 2 : played.Suit, after.ActiveColor, "a wild takes the chosen colour");
        }
        else
        {
            Assert.IsTrue(engine.HandleCommand(turnId, new PokerClientCommand { Type = "action", SequenceNumber = 2, ActionType = 0 }).StateChanged);
            var after = ReadMessage(engine.CreateSnapshotMessage(turnId));
            Assert.HasCount(8, after.PrivateHoleCards!);
        }
    }

    [TestMethod]
    public void BotRoom_PlaysToTheEnd_PaysThePotToTheWinner_AndNeverSettlesCoins()
    {
        var engine = new UltimaTableEngine(Guid.NewGuid(), allowBots: true, roundStake: 20);
        var human = Guid.NewGuid();
        engine.AddMember(human, "Humano", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(human, new PokerClientCommand { Type = "sit", SeatIndex = 0 });
        engine.HandleCommand(human, new PokerClientCommand { Type = "addbot" });
        engine.HandleCommand(human, new PokerClientCommand { Type = "addbot" });

        PokerRoomSnapshot snap = ReadMessage(engine.CreateSnapshotMessage(human)).Snapshot!;
        for (var step = 0; step < 4000 && snap.Street != 6; step++)
        {
            engine.Tick(snap.TurnSeat == 0 ? 21f : 1f);
            snap = ReadMessage(engine.CreateSnapshotMessage(human)).Snapshot!;
        }

        Assert.AreEqual(6, snap.Street, "the round ends");
        var winner = snap.Seats.Single(seat => seat.IsWinner);
        var pot = snap.Seats.Where(seat => seat.Occupied).Sum(seat => seat.TotalHandContribution);
        Assert.AreEqual(20 * snap.Seats.Count(seat => seat.Occupied && !seat.WaitingForNextHand), pot);
        var startingStack = winner.SeatIndex == 0 ? 1200L : 900L;
        Assert.AreEqual(startingStack - 20 + pot, winner.Stack, "the winner takes everyone's stake");
        Assert.IsEmpty(engine.DrainPendingWalletSettlements());
    }

    [TestMethod]
    public void StakeVote_NeedsEverySeatedPlayer_AndAppliesBetweenRounds()
    {
        var engine = new UltimaTableEngine(Guid.NewGuid(), allowBots: false);
        var alice = Guid.NewGuid();
        var bruno = Guid.NewGuid();
        engine.AddMember(alice, "Alice", isSpectator: false, startingCoins: 5000);
        engine.AddMember(bruno, "Bruno", isSpectator: false, startingCoins: 5000);
        engine.HandleCommand(alice, new PokerClientCommand { Type = "sit", SeatIndex = 0 });

        // Alone at the table: her vote is everyone's vote.
        Assert.IsTrue(engine.HandleCommand(alice, new PokerClientCommand { Type = "stakevote", TargetAmount = 50 }).StateChanged);
        Assert.AreEqual(50, engine.RoundStake);
        Assert.IsFalse(engine.HandleCommand(alice, new PokerClientCommand { Type = "stakevote", TargetAmount = 33 }).StateChanged, "only offered stakes");

        engine.HandleCommand(bruno, new PokerClientCommand { Type = "sit", SeatIndex = 1 });
        engine.StartIdleTable();
        engine.Tick(1.3f);
        Assert.IsTrue(engine.HandleCommand(alice, new PokerClientCommand { Type = "stakevote", TargetAmount = 100 }).StateChanged);
        var pending = ReadMessage(engine.CreateSnapshotMessage(bruno)).Snapshot!.StakeVote;
        Assert.AreEqual(100, pending.ProposedStake);
        Assert.AreEqual(1, pending.Votes);
        Assert.AreEqual(2, pending.Needed);
        Assert.IsFalse(pending.LocalVoted);

        Assert.IsTrue(engine.HandleCommand(bruno, new PokerClientCommand { Type = "stakevote", TargetAmount = 100 }).StateChanged);
        engine.Tick(0.1f);
        Assert.AreEqual(50, engine.RoundStake, "a round in progress keeps its stake");

        // Bruno leaves mid-round: Alice wins, and at the round break the stake every seated player agreed on applies.
        engine.HandleCommand(bruno, new PokerClientCommand { Type = "stand" });
        var afterLeave = ReadMessage(engine.CreateSnapshotMessage(alice)).Snapshot!;
        Assert.AreEqual(6, afterLeave.Street);
        Assert.IsTrue(afterLeave.Seats[0].IsWinner);
        engine.Tick(0.1f);
        Assert.AreEqual(100, engine.RoundStake, "every seated player agreed");
    }

    [TestMethod]
    public void Lobby_KeepsStakeAndSceneryForEveryMode()
    {
        var service = new CoopLobbyService(TimeProvider.System);
        var ultima = service.Create(Guid.NewGuid(), "Host", "Mesa colorida", gameMode: "ultima", roundStake: 50, scenery: "party-hall").Lobby!;
        Assert.AreEqual(50, ultima.RoundStake);
        Assert.AreEqual("party-hall", ultima.Scenery);
        Assert.AreEqual(6, ultima.PlayerCapacity);

        var odd = service.Create(Guid.NewGuid(), "Host", "Valor estranho", gameMode: "ultima", roundStake: 37, scenery: "lua").Lobby!;
        Assert.AreEqual(UltimaTableEngine.DefaultStake, odd.RoundStake);
        Assert.AreEqual(RoomSceneries.Default, odd.Scenery);

        var poker = service.Create(Guid.NewGuid(), "Host", "Poker de sexta", gameMode: "poker", roundStake: 50).Lobby!;
        Assert.AreEqual(50, poker.RoundStake);

        var truco = service.Create(Guid.NewGuid(), "Host", "Truco sem valor", gameMode: "truco").Lobby!;
        Assert.AreEqual(TableStakes.Default, truco.RoundStake);

        service.UpdateRoundStake(ultima.LobbyId, 200);
        Assert.AreEqual(200, service.List().Single(summary => summary.LobbyId == ultima.LobbyId).RoundStake);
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
