using System.IO.Compression;
using System.Text.Json;
using Games.MassiveServer.Services;

namespace Games.MassiveServer.Tests;

[TestClass]
public sealed class ChipTableEngineTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [TestMethod]
    public void ChipTable_RejectsCoinSitBotsAndRankedVote()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: true, chipTable: true);
        var player = Guid.NewGuid();
        engine.AddMember(player, "Ana", isSpectator: false);

        Assert.IsFalse(engine.HandleCommand(player, new PokerClientCommand { Type = "sit", BuyInAmount = 100 }).StateChanged);
        Assert.IsFalse(engine.HandleCommand(player, new PokerClientCommand { Type = "addbot" }).StateChanged);
        Assert.IsFalse(engine.HandleCommand(player, new PokerClientCommand { Type = "rankedvote" }).StateChanged);
        Assert.IsFalse(engine.AllowBots);
        Assert.IsFalse(engine.IsPersistentWallet);
        Assert.IsFalse(engine.IsSeated(player));
    }

    [TestMethod]
    public void SeatWithChips_UsesChipBlindsAndChipSnapshot()
    {
        var (engine, ana, bia, _, _) = SeatTwo(120, 80);

        var snapshot = ReadMessage(engine.CreateSnapshotMessage(ana)).Snapshot!;

        Assert.IsTrue(snapshot.IsChipTable);
        Assert.AreEqual(1, snapshot.SmallBlind);
        Assert.AreEqual(2, snapshot.BigBlind);
        Assert.AreEqual("fichas", snapshot.CurrencyLabel);
        Assert.AreEqual(0, snapshot.LocalWalletBalance);
        Assert.AreEqual(200, snapshot.Seats.Sum(seat => seat.Stack) + snapshot.PotTotal);
        Assert.IsTrue(engine.IsSeated(bia));
    }

    [TestMethod]
    public void FinishedHand_ReportsEveryChipStack_AndTheTotalIsConserved()
    {
        var (engine, ana, bia, anaSession, biaSession) = SeatTwo(120, 80);

        PlayUntilShowdownByFolding(engine, ana, bia);
        var events = engine.DrainChipEvents();

        var report = events.OfType<ChipHandReportEvent>().Single();
        Assert.HasCount(2, report.Stacks);
        Assert.AreEqual(200, report.Stacks.Sum(stack => stack.StackUnits));
        CollectionAssert.AreEquivalent(new[] { anaSession, biaSession }, report.Stacks.Select(stack => stack.SessionId).ToArray());
        Assert.IsEmpty(engine.DrainChipEvents());
    }

    [TestMethod]
    public void StandingBetweenHands_CashesTheSessionOut()
    {
        var (engine, ana, bia, anaSession, _) = SeatTwo(120, 80);
        PlayUntilShowdownByFolding(engine, ana, bia);
        engine.DrainChipEvents();

        // Leave during the showdown pause (between hands).
        engine.HandleCommand(ana, new PokerClientCommand { Type = "stand" });
        var cashOut = engine.DrainChipEvents().OfType<ChipCashOutEvent>().Single();

        Assert.AreEqual(anaSession, cashOut.SessionId);
        Assert.AreEqual(ana, cashOut.UserId);
        Assert.IsFalse(engine.IsSeated(ana));
        Assert.DoesNotContain(anaSession, engine.ChipSessionIds);
    }

    [TestMethod]
    public void SeatWithChips_OnAnOccupiedTableWithoutSeats_Fails()
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false, chipTable: true);
        var players = Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToArray();
        foreach (var player in players)
        {
            engine.AddMember(player, "P", isSpectator: false);
        }

        for (var index = 0; index < 9; index++)
        {
            Assert.IsTrue(engine.SeatWithChips(players[index], index, Guid.NewGuid(), 50, null, null));
        }

        Assert.IsFalse(engine.SeatWithChips(players[9], 0, Guid.NewGuid(), 50, null, null));
    }

    private static (PokerTableEngine Engine, Guid Ana, Guid Bia, Guid AnaSession, Guid BiaSession) SeatTwo(long anaUnits, long biaUnits)
    {
        var engine = new PokerTableEngine(Guid.NewGuid(), allowBots: false, chipTable: true);
        var ana = Guid.NewGuid();
        var bia = Guid.NewGuid();
        var anaSession = Guid.NewGuid();
        var biaSession = Guid.NewGuid();
        engine.AddMember(ana, "Ana", isSpectator: false);
        engine.AddMember(bia, "Bia", isSpectator: false);
        Assert.IsTrue(engine.SeatWithChips(ana, 0, anaSession, anaUnits, null, null));
        Assert.IsTrue(engine.SeatWithChips(bia, 1, biaSession, biaUnits, null, null));
        engine.StartIdleTable();
        engine.Tick(1.3f);
        return (engine, ana, bia, anaSession, biaSession);
    }

    private static void PlayUntilShowdownByFolding(PokerTableEngine engine, Guid ana, Guid bia)
    {
        var snapshot = ReadMessage(engine.CreateSnapshotMessage(ana)).Snapshot!;
        Assert.AreEqual(2, snapshot.Street, "The hand should be on the preflop betting street.");
        var actor = snapshot.TurnSeat == 0 ? ana : bia;
        Assert.IsTrue(engine.HandleCommand(actor, new PokerClientCommand
        {
            Type = "action",
            HandId = snapshot.HandId,
            SequenceNumber = 1,
            ActionType = 0
        }).StateChanged);
        Assert.AreEqual(6, ReadMessage(engine.CreateSnapshotMessage(ana)).Snapshot!.Street);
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
