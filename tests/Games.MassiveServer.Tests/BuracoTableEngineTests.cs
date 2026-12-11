using System.IO.Compression;
using System.Text.Json;
using Games.MassiveServer.Services;

namespace Games.MassiveServer.Tests;

[TestClass]
public sealed class BuracoTableEngineTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static PokerCard C(int rank, int suit = 0) => new() { Rank = rank, Suit = suit };

    [TestMethod]
    public void Deck_IsTwoStandardDecks()
    {
        var deck = BuracoRules.CreateDeck();
        Assert.HasCount(104, deck);
        Assert.AreEqual(8, deck.Count(card => card.Rank == BuracoRules.WildRank));
        Assert.AreEqual(2, deck.Count(card => card.Rank == 14 && card.Suit == 3));
    }

    [TestMethod]
    public void TryArrange_AcceptsSuitSequencesWithAtMostOneWild()
    {
        Assert.IsTrue(BuracoRules.TryArrange([C(5), C(3), C(4)], out var run, out var clean));
        Assert.IsTrue(clean);
        CollectionAssert.AreEqual(new[] { 3, 4, 5 }, run.Select(card => card.Rank).ToArray());

        Assert.IsTrue(BuracoRules.TryArrange([C(3), C(6), C(4), C(2, 1)], out run, out clean), "a wild fills the gap");
        Assert.IsFalse(clean);
        CollectionAssert.AreEqual(new[] { 3, 4, 2, 6 }, run.Select(card => card.Rank).ToArray());

        Assert.IsTrue(BuracoRules.TryArrange([C(14), C(2), C(3)], out run, out clean), "A-2-3 of the same suit is clean");
        Assert.IsTrue(clean);
        Assert.IsTrue(BuracoRules.TryArrange([C(12), C(13), C(14)], out _, out clean), "ace high");
        Assert.IsTrue(clean);
        Assert.IsTrue(BuracoRules.TryArrange([C(13), C(14), C(2, 2)], out run, out _), "the wild stands for the queen");
        Assert.AreEqual(BuracoRules.WildRank, run[0].Rank);

        Assert.IsFalse(BuracoRules.TryArrange([C(3), C(4)], out _, out _), "3+ cards");
        Assert.IsFalse(BuracoRules.TryArrange([C(3), C(4), C(5, 1)], out _, out _), "one suit");
        Assert.IsFalse(BuracoRules.TryArrange([C(3), C(3), C(4)], out _, out _), "no repeated value");
        Assert.IsFalse(BuracoRules.TryArrange([C(3), C(6), C(2, 1)], out _, out _), "one wild fills one gap");
        Assert.IsFalse(BuracoRules.TryArrange([C(3), C(2, 1), C(2, 2)], out _, out _), "at most one wild");
    }

    [TestMethod]
    public void Round_DealsHandsAndMortos_AndEnforcesDrawThenDiscard()
    {
        var engine = new BuracoTableEngine(Guid.NewGuid(), allowBots: false, roundStake: 50);
        var alice = Guid.NewGuid();
        var bruno = Guid.NewGuid();
        engine.AddMember(alice, "Alice", isSpectator: false, startingCoins: 2000);
        engine.AddMember(bruno, "Bruno", isSpectator: false, startingCoins: 2000);
        engine.HandleCommand(alice, new PokerClientCommand { Type = "sit", SeatIndex = 0 });
        engine.HandleCommand(bruno, new PokerClientCommand { Type = "sit", SeatIndex = 1 });
        engine.StartIdleTable();
        engine.Tick(1.5f);

        var message = ReadMessage(engine.CreateSnapshotMessage(alice));
        var snap = message.Snapshot!;
        Assert.AreEqual("buraco", snap.GameCode);
        Assert.AreEqual(2, snap.Street);
        Assert.AreEqual(100, snap.PotTotal);
        Assert.HasCount(11, message.PrivateHoleCards!);
        Assert.AreEqual(2, snap.MortosRemaining);
        Assert.HasCount(1, snap.CommunityCards);
        Assert.AreEqual(104 - 22 - 22 - 1, snap.DrawPileCount);

        var turnId = snap.TurnSeat == 0 ? alice : bruno;
        var otherId = turnId == alice ? bruno : alice;
        Assert.IsFalse(engine.HandleCommand(otherId, Action(1, BuracoTableEngine.ActionDraw)).StateChanged, "not your turn");
        Assert.IsFalse(engine.HandleCommand(turnId, Action(1, BuracoTableEngine.ActionDiscard)).StateChanged, "draw first");

        Assert.IsTrue(engine.HandleCommand(turnId, Action(2, BuracoTableEngine.ActionTakeDiscard)).StateChanged);
        var mine = ReadMessage(engine.CreateSnapshotMessage(turnId));
        Assert.HasCount(12, mine.PrivateHoleCards!);
        Assert.IsEmpty(mine.Snapshot!.CommunityCards);
        Assert.IsTrue(mine.Snapshot.LocalHasDrawn);
        Assert.IsFalse(engine.HandleCommand(turnId, Action(3, BuracoTableEngine.ActionDraw)).StateChanged, "one draw per turn");

        Assert.IsTrue(engine.HandleCommand(turnId, Action(4, BuracoTableEngine.ActionDiscard, 0)).StateChanged);
        var after = ReadMessage(engine.CreateSnapshotMessage(turnId)).Snapshot!;
        Assert.HasCount(1, after.CommunityCards);
        Assert.AreNotEqual(snap.TurnSeat, after.TurnSeat, "discarding ends the turn");
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(4)]
    public void BotRoom_PlaysToTheEnd_KeepsEveryCard_AndPaysTheWinningTeam(int players)
    {
        for (var game = 0; game < 25; game++)
        {
            var engine = new BuracoTableEngine(Guid.NewGuid(), allowBots: true, roundStake: 20);
            var human = Guid.NewGuid();
            engine.AddMember(human, "Humano", isSpectator: false, startingCoins: 1200);
            engine.HandleCommand(human, new PokerClientCommand { Type = "sit", SeatIndex = 0 });
            for (var i = 1; i < players; i++)
            {
                engine.HandleCommand(human, new PokerClientCommand { Type = "addbot" });
            }

            PokerRoomSnapshot snap = ReadMessage(engine.CreateSnapshotMessage(human)).Snapshot!;
            for (var step = 0; step < 6000 && snap.Street != 6; step++)
            {
                engine.Tick(snap.TurnSeat == 0 ? 46f : 1.2f); // the AFK human plays on timeout
                snap = ReadMessage(engine.CreateSnapshotMessage(human)).Snapshot!;
                if (snap.Street == 2)
                {
                    var cards = snap.Seats.Sum(seat => seat.HoleCardCount) + snap.Melds.Sum(meld => meld.Cards.Length)
                        + snap.DrawPileCount + snap.CommunityCards.Length + snap.MortosRemaining * BuracoTableEngine.HandSize;
                    Assert.AreEqual(104, cards, "no card appears or vanishes");
                    Assert.IsTrue(snap.Melds.All(meld => BuracoRules.TryArrange(meld.Cards, out _, out _)), "every meld on the table is valid");
                }
            }

            Assert.AreEqual(6, snap.Street, "the round ends");
            var seated = snap.Seats.Where(seat => seat.Occupied).ToArray();
            var playing = seated.Count(seat => !seat.WaitingForNextHand);
            Assert.IsTrue(playing is 2 or 4, "1x1 or 2x2");
            Assert.AreEqual(20L * playing, seated.Sum(seat => seat.TotalHandContribution));
            Assert.AreEqual(1200L + 900L * (players - 1), seated.Sum(seat => seat.Stack), "the pot is only moved between players");
            if (snap.TeamAScore != snap.TeamBScore)
            {
                var winningTeam = snap.TeamAScore > snap.TeamBScore ? 0 : 1;
                Assert.IsTrue(seated.Where(seat => !seat.WaitingForNextHand).All(seat => seat.IsWinner == (seat.SeatIndex % 2 == winningTeam)), "the team with more points wins");
            }

            Assert.IsEmpty(engine.DrainPendingWalletSettlements());
        }
    }

    [TestMethod]
    public void Table_WaitsForBalancedTeams()
    {
        var engine = new BuracoTableEngine(Guid.NewGuid(), allowBots: true);
        var human = Guid.NewGuid();
        engine.AddMember(human, "Humano", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(human, new PokerClientCommand { Type = "sit", SeatIndex = 0 });
        engine.HandleCommand(human, new PokerClientCommand { Type = "addbot" });
        engine.StartIdleTable();
        engine.Tick(1.5f);
        Assert.AreEqual(2, ReadMessage(engine.CreateSnapshotMessage(human)).Snapshot!.Street, "1x1 starts");

        var waiting = new BuracoTableEngine(Guid.NewGuid(), allowBots: true);
        waiting.AddMember(human, "Humano", isSpectator: false, startingCoins: 1200);
        waiting.HandleCommand(human, new PokerClientCommand { Type = "sit", SeatIndex = 0 });
        waiting.HandleCommand(human, new PokerClientCommand { Type = "sit", SeatIndex = 2 });
        var snap = ReadMessage(waiting.CreateSnapshotMessage(human)).Snapshot!;
        Assert.AreEqual(0, snap.Street, "a single team cannot start");
    }

    [TestMethod]
    public void Lobby_GivesBuracoAStakeAndFourSeats()
    {
        var service = new CoopLobbyService(TimeProvider.System);
        var lobby = service.Create(Guid.NewGuid(), "Host", "Buraco de domingo", gameMode: "buraco", roundStake: 100).Lobby!;
        Assert.AreEqual(100, lobby.RoundStake);
        Assert.AreEqual(4, lobby.PlayerCapacity);
    }

    private static PokerClientCommand Action(int sequence, int actionType, long target = 0) =>
        new() { Type = "action", SequenceNumber = sequence, ActionType = actionType, TargetAmount = target };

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
