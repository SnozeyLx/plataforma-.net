using System.IO.Compression;
using System.Text.Json;
using Games.MassiveServer.Services;

namespace Games.MassiveServer.Tests;

[TestClass]
public sealed class RankedTableSwitchTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [TestMethod]
    public void Vote_IsBlockedWhileABotIsSeated()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: true);
        var p1 = Guid.NewGuid();
        engine.AddMember(p1, "Alice", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });
        engine.HandleCommand(p1, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });

        Assert.IsFalse(engine.HandleCommand(p1, new PokerClientCommand { Type = "rankedvote" }).StateChanged);
        var vote = ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!.RankedVote;
        Assert.IsTrue(vote.Available);
        Assert.IsFalse(vote.LocalCanVote);
        Assert.AreEqual(0, vote.Votes);
        Assert.IsFalse(string.IsNullOrEmpty(vote.BlockedReason));
    }

    [TestMethod]
    public void UnanimousVote_SwitchesTableToPersistentCoinsAfterTheHand()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: true);
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        engine.AddMember(p1, "Alice", isSpectator: false, startingCoins: 1200);
        engine.AddMember(p2, "Bob", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });
        engine.HandleCommand(p2, new PokerClientCommand { Type = "sit", SeatIndex = 1, BuyInAmount = 300 });
        engine.Tick(1.4f);

        Assert.IsTrue(engine.HandleCommand(p1, new PokerClientCommand { Type = "rankedvote" }).StateChanged);
        var partial = ReadMessage(engine.CreateSnapshotMessage(p2)).Snapshot!.RankedVote;
        Assert.AreEqual(1, partial.Votes);
        Assert.AreEqual(2, partial.Needed);
        Assert.IsFalse(partial.LocalVoted);
        Assert.IsFalse(engine.RankedSwitchAwaitingBalances);

        Assert.IsTrue(engine.HandleCommand(p2, new PokerClientCommand { Type = "rankedvote" }).StateChanged);
        Assert.IsTrue(engine.RankedSwitchAwaitingBalances);
        CollectionAssert.AreEquivalent(new[] { p1, p2 }, engine.WalletMemberIds.ToArray());
        Assert.IsFalse(engine.HandleCommand(p1, new PokerClientCommand { Type = "addbot" }).StateChanged);

        engine.ProvideRankedBalances(new Dictionary<Guid, long> { [p1] = 5_000, [p2] = 50 });
        Assert.IsFalse(engine.RankedSwitchAwaitingBalances);
        Assert.IsTrue(engine.AllowBots, "The switch must wait for the current hand to finish.");

        // Finish the hand: whoever acts folds.
        var snapshot = ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!;
        var actor = snapshot.TurnSeat == 0 ? p1 : p2;
        engine.HandleCommand(actor, new PokerClientCommand
        {
            Type = "action",
            HandId = snapshot.HandId,
            SequenceNumber = 1,
            ActionType = 0
        });
        for (var i = 0; i < 20 && engine.AllowBots; i++)
        {
            engine.Tick(0.1f);
        }

        Assert.IsFalse(engine.AllowBots);
        Assert.IsTrue(engine.IsPersistentWallet);
        var after1 = ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!;
        var after2 = ReadMessage(engine.CreateSnapshotMessage(p2)).Snapshot!;
        Assert.AreEqual(300, after1.Seats[0].Stack);
        Assert.AreEqual(4_700, after1.LocalWalletBalance);
        Assert.AreEqual(50, after2.Seats[1].Stack);
        Assert.AreEqual(0, after2.LocalWalletBalance);
        Assert.IsFalse(after1.RankedVote.Available);
        Assert.IsEmpty(engine.DrainPendingWalletSettlements());
        Assert.IsFalse(engine.HandleCommand(p1, new PokerClientCommand { Type = "addbot" }).StateChanged);
    }

    [TestMethod]
    public void FailedBalanceLoad_CancelsTheVote()
    {
        var engine = new BlackjackTableEngine(Guid.NewGuid(), allowBots: true);
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        engine.AddMember(p1, "Alice", isSpectator: false, startingCoins: 1200);
        engine.AddMember(p2, "Bob", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 300 });
        engine.HandleCommand(p2, new PokerClientCommand { Type = "sit", SeatIndex = 1, BuyInAmount = 300 });
        engine.HandleCommand(p1, new PokerClientCommand { Type = "rankedvote" });
        engine.HandleCommand(p2, new PokerClientCommand { Type = "rankedvote" });
        Assert.IsTrue(engine.RankedSwitchAwaitingBalances);

        engine.ProvideRankedBalances(null);

        Assert.IsFalse(engine.RankedSwitchAwaitingBalances);
        Assert.IsTrue(engine.AllowBots);
        Assert.AreEqual(0, ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!.RankedVote.Votes);
    }

    [TestMethod]
    public void Sit_UsesTheAccountNameInsteadOfTheClientName()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: true);
        var p1 = Guid.NewGuid();
        engine.AddMember(p1, "RichardMag", isSpectator: false, startingCoins: 1200);
        engine.HandleCommand(p1, new PokerClientCommand { Type = "sit", SeatIndex = 0, DisplayName = "Jogador" });

        Assert.AreEqual("RichardMag", ReadMessage(engine.CreateSnapshotMessage(p1)).Snapshot!.Seats[0].DisplayName);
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
