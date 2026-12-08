using System.IO.Compression;
using System.Text.Json;
using Games.MassiveServer.Services;

namespace Games.MassiveServer.Tests;

/// <summary>Plays many random hands and checks the money rules hand by hand: a loss never adds chips,
/// only a real gain is flagged as a win and the stack the client sees matches the settlement.</summary>
[TestClass]
public sealed class BlackjackSettlementTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RandomHands_NeverPayALossAndOnlyFlagRealGains(bool withBots)
    {
        var rng = new Random(1234);
        var engine = new BlackjackTableEngine(Guid.NewGuid(), allowBots: withBots);
        var player = Guid.NewGuid();
        engine.AddMember(player, "Tester", isSpectator: false, startingCoins: 100_000);
        engine.HandleCommand(player, new PokerClientCommand { Type = "sit", SeatIndex = 0, BuyInAmount = 5_000 });
        if (withBots)
        {
            engine.HandleCommand(player, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });
            engine.HandleCommand(player, new PokerClientCommand { Type = "addbot", BuyInAmount = 300 });
        }

        var seq = 0;
        var showdowns = 0;
        string? lastHand = null;
        long stackBeforeHand = -1;
        for (var step = 0; step < 20_000 && showdowns < 400; step++)
        {
            var snap = Read(engine.CreateSnapshotMessage(player)).Snapshot!;
            var me = snap.Seats[0];
            if (snap.Street == 1 && snap.HandId != lastHand)
            {
                lastHand = snap.HandId;
                stackBeforeHand = me.Stack;
                engine.HandleCommand(player, new PokerClientCommand { Type = "action", SequenceNumber = ++seq, ActionType = 3, TargetAmount = rng.Next(20, 200) });
            }
            else if (snap.Street == 2 && snap.TurnSeat == 0)
            {
                engine.HandleCommand(player, new PokerClientCommand { Type = "action", HandId = snap.HandId, SequenceNumber = ++seq, ActionType = rng.Next(0, 4) switch { 0 => 1, 1 => 2, 2 => 2, _ => 3 } });
                continue;
            }
            else if (snap.Street == 6)
            {
                var stat = snap.RoundStats.Single(s => s.IsLocalPlayer);
                Assert.AreEqual(me.Stack, stat.FinalStack, "stack shown vs settled");
                Assert.AreEqual(stackBeforeHand + stat.NetDelta, stat.FinalStack, $"net delta ({stat.StatusLabel})");
                Assert.AreEqual(stat.NetDelta > 0, stat.IsWinner, $"winner flag ({stat.StatusLabel}, {stat.NetDelta})");
                if (stat.StatusLabel.StartsWith("Perdeu") || stat.StatusLabel.StartsWith("Estourou") || stat.StatusLabel.StartsWith("Dealer"))
                    Assert.AreEqual(-stat.TotalBet, stat.NetDelta, $"loss pays nothing ({stat.StatusLabel})");
                if (stat.StatusLabel.StartsWith("Empate"))
                    Assert.AreEqual(0L, stat.NetDelta, "push returns the bet");
                showdowns++;
                engine.HandleCommand(player, new PokerClientCommand { Type = "advanceshowdown" });
                engine.HandleCommand(player, new PokerClientCommand { Type = "action", SequenceNumber = ++seq, ActionType = 3, TargetAmount = rng.Next(20, 200) });
            }

            engine.Tick(0.5f);
        }

        Assert.IsGreaterThan(20, showdowns); // the player may go broke early; every hand played was checked above
    }

    private static PokerServerMessage Read(byte[] payload)
    {
        if (payload.Length > 0 && payload[0] == 1)
        {
            using var input = new MemoryStream(payload, 1, payload.Length - 1);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            return JsonSerializer.Deserialize<PokerServerMessage>(gzip, JsonOptions)!;
        }

        return JsonSerializer.Deserialize<PokerServerMessage>(payload, JsonOptions)!;
    }
}
