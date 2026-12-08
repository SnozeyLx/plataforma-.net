using Games.MassiveServer.Contracts;
using Games.MassiveServer.Services;

namespace Games.MassiveServer.Tests;

[TestClass]
public sealed class CoopLobbyServiceTests
{
    [TestMethod]
    public void Create_AddsHostAsPlayerAndReturnsCounts()
    {
        var service = CreateService(new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var hostId = Guid.NewGuid();

        var result = service.Create(hostId, "Host", "Friday Night Poker");

        Assert.AreEqual(CoopLobbyOperationStatus.Success, result.Status);
        Assert.IsNotNull(result.Lobby);
        Assert.AreEqual("player", result.Lobby.MyRole);
        Assert.AreEqual(1, result.Lobby.PlayerCount);
        Assert.AreEqual(0, result.Lobby.SpectatorCount);
        Assert.IsTrue(result.Lobby.Members[0].IsHost);
        Assert.AreEqual(0, result.Lobby.SeatedCount, "Creating a room does not seat the host.");
        Assert.AreEqual(1, result.Lobby.WatchingCount);
    }

    [TestMethod]
    public void UpdateTableState_PublishesSeatedCountAndNoBotsSwitch()
    {
        var service = CreateService(new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var hostId = Guid.NewGuid();
        var lobby = service.Create(hostId, "Host", "Bot Table", allowBots: true).Lobby!;

        service.UpdateTableState(lobby.LobbyId, seatedCount: 3, seatedHumanCount: 1, allowBots: true);
        var summary = service.List().Single();
        Assert.AreEqual(3, summary.SeatedCount);
        Assert.AreEqual(0, summary.WatchingCount);
        Assert.IsTrue(summary.AllowBots);

        service.UpdateTableState(lobby.LobbyId, seatedCount: 1, seatedHumanCount: 1, allowBots: false);
        Assert.IsFalse(service.List().Single().AllowBots);
    }

    [TestMethod]
    public void CreateAndJoin_StoresPrivateRoomSettingsAndChecksPassword()
    {
        var service = CreateService(new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var hostId = Guid.NewGuid();
        var created = service.Create(
            hostId,
            "Host",
            "Private Poker",
            isPrivate: true,
            password: "table123",
            gameMode: "POKER",
            allowBots: true);

        Assert.AreEqual(CoopLobbyOperationStatus.Success, created.Status);
        Assert.IsTrue(created.Lobby!.IsPrivate);
        Assert.AreEqual("poker", created.Lobby.GameMode);
        Assert.IsTrue(created.Lobby.AllowBots);

        var wrongPassword = service.Join(
            created.Lobby.LobbyId,
            Guid.NewGuid(),
            "Guest",
            CoopLobbyRole.Player,
            "incorrect");
        var validPassword = service.Join(
            created.Lobby.LobbyId,
            Guid.NewGuid(),
            "Guest",
            CoopLobbyRole.Player,
            "table123");

        Assert.AreEqual(CoopLobbyOperationStatus.InvalidPassword, wrongPassword.Status);
        Assert.AreEqual(CoopLobbyOperationStatus.Success, validPassword.Status);
    }

    [TestMethod]
    public void Create_RejectsMissingPrivatePasswordAndUnsupportedGameMode()
    {
        var service = CreateService(new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        var missingPassword = service.Create(
            Guid.NewGuid(),
            "Host",
            "Private Poker",
            isPrivate: true);
        var unsupportedMode = service.Create(
            Guid.NewGuid(),
            "Host",
            "Other Game",
            gameMode: "canastra");

        Assert.AreEqual(CoopLobbyOperationStatus.InvalidPassword, missingPassword.Status);
        Assert.AreEqual(CoopLobbyOperationStatus.UnsupportedGameMode, unsupportedMode.Status);
    }

    [TestMethod]
    public void Create_SupportsMultipleCardModesWithModeSpecificCapacities()
    {
        var service = CreateService(new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        var omaha = service.Create(Guid.NewGuid(), "H1", "Omaha Table", gameMode: "omaha", allowBots: true);
        var shortDeck = service.Create(Guid.NewGuid(), "H2", "Short Deck Table", gameMode: "short-deck");
        var blackjack = service.Create(Guid.NewGuid(), "H3", "Blackjack 21", gameMode: "blackjack", allowBots: true);
        var truco = service.Create(Guid.NewGuid(), "H4", "Truco Paulista", gameMode: "truco");

        Assert.AreEqual(CoopLobbyOperationStatus.Success, omaha.Status);
        Assert.AreEqual(9, omaha.Lobby!.PlayerCapacity);
        Assert.IsTrue(omaha.Lobby.AllowBots);

        Assert.AreEqual(CoopLobbyOperationStatus.Success, shortDeck.Status);
        Assert.AreEqual(9, shortDeck.Lobby!.PlayerCapacity);

        Assert.AreEqual(CoopLobbyOperationStatus.Success, blackjack.Status);
        Assert.AreEqual(7, blackjack.Lobby!.PlayerCapacity);

        Assert.AreEqual(CoopLobbyOperationStatus.Success, truco.Status);
        Assert.AreEqual(4, truco.Lobby!.PlayerCapacity);

        for (var i = 0; i < 3; i++)
        {
            Assert.AreEqual(
                CoopLobbyOperationStatus.Success,
                service.Join(truco.Lobby.LobbyId, Guid.NewGuid(), "Player " + i, CoopLobbyRole.Player).Status);
        }

        Assert.AreEqual(
            CoopLobbyOperationStatus.RoleCapacityReached,
            service.Join(truco.Lobby.LobbyId, Guid.NewGuid(), "Overflow", CoopLobbyRole.Player).Status);
    }

    [TestMethod]
    public void Join_TracksPlayerAndSpectatorCountsAndEnforcesPlayerCapacity()
    {
        var service = CreateService(new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var created = service.Create(Guid.NewGuid(), "Host", "Friday Night Poker");
        var lobbyId = created.Lobby!.LobbyId;

        for (var index = 0; index < CoopLobbyService.PlayerCapacity - 1; index++)
        {
            var result = service.Join(
                lobbyId,
                Guid.NewGuid(),
                $"Player {index}",
                CoopLobbyRole.Player);
            Assert.AreEqual(CoopLobbyOperationStatus.Success, result.Status);
        }

        var spectator = service.Join(
            lobbyId,
            Guid.NewGuid(),
            "Spectator",
            CoopLobbyRole.Spectator);
        var extraPlayer = service.Join(
            lobbyId,
            Guid.NewGuid(),
            "Extra Player",
            CoopLobbyRole.Player);
        var lobby = service.Get(lobbyId, Guid.Empty);

        Assert.AreEqual(CoopLobbyOperationStatus.Success, spectator.Status);
        Assert.AreEqual(CoopLobbyOperationStatus.RoleCapacityReached, extraPlayer.Status);
        Assert.AreEqual(CoopLobbyService.PlayerCapacity, lobby?.PlayerCount);
        Assert.AreEqual(1, lobby?.SpectatorCount);
    }

    [TestMethod]
    public void Join_EnforcesSpectatorCapacity()
    {
        var service = CreateService(new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var lobby = service.Create(Guid.NewGuid(), "Host", "Friday Night Poker").Lobby!;

        for (var index = 0; index < CoopLobbyService.SpectatorCapacity; index++)
        {
            var result = service.Join(
                lobby.LobbyId,
                Guid.NewGuid(),
                $"Spectator {index}",
                CoopLobbyRole.Spectator);
            Assert.AreEqual(CoopLobbyOperationStatus.Success, result.Status);
        }

        var extraSpectator = service.Join(
            lobby.LobbyId,
            Guid.NewGuid(),
            "Extra Spectator",
            CoopLobbyRole.Spectator);

        Assert.AreEqual(CoopLobbyOperationStatus.RoleCapacityReached, extraSpectator.Status);
        Assert.AreEqual(CoopLobbyService.SpectatorCapacity, service.Get(lobby.LobbyId, Guid.Empty)?.SpectatorCount);
    }

    [TestMethod]
    public void Join_IsIdempotentForSameRoomAndRejectsMembershipInAnotherRoom()
    {
        var service = CreateService(new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var userId = Guid.NewGuid();
        var firstLobby = service.Create(userId, "Host", "First Room").Lobby!;
        var secondLobby = service.Create(Guid.NewGuid(), "Host 2", "Second Room").Lobby!;

        var repeatedJoin = service.Join(
            firstLobby.LobbyId,
            userId,
            "Host",
            CoopLobbyRole.Player);
        var otherRoomJoin = service.Join(
            secondLobby.LobbyId,
            userId,
            "Host",
            CoopLobbyRole.Player);

        Assert.AreEqual(CoopLobbyOperationStatus.Success, repeatedJoin.Status);
        Assert.AreEqual(1, repeatedJoin.Lobby?.PlayerCount);
        Assert.AreEqual(CoopLobbyOperationStatus.AlreadyInLobby, otherRoomJoin.Status);
    }

    [TestMethod]
    public void EmptyRoom_ExpiresThreeMinutesAfterLastMemberLeaseEnds()
    {
        var timeProvider = new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var service = CreateService(timeProvider);
        var hostId = Guid.NewGuid();
        var lobby = service.Create(hostId, "Host", "Friday Night Poker").Lobby!;

        timeProvider.Advance(TimeSpan.FromSeconds(21));

        Assert.IsFalse(service.Heartbeat(lobby.LobbyId, hostId));
        Assert.AreEqual(0, service.Get(lobby.LobbyId, hostId)?.PlayerCount);
        Assert.HasCount(1, service.List());

        timeProvider.Advance(TimeSpan.FromMinutes(2));
        Assert.HasCount(1, service.List());

        timeProvider.Advance(TimeSpan.FromMinutes(1));
        Assert.IsNull(service.Get(lobby.LobbyId, hostId));
        Assert.IsEmpty(service.List());
    }

    [TestMethod]
    public void ChipTable_DoesNotSeatTheCreator_AndStaysOpenWhileEmpty()
    {
        var timeProvider = new AdjustableTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var service = CreateService(timeProvider);
        var staffId = Guid.NewGuid();

        var created = service.Create(staffId, "Staff", "Torneio de sexta", gameMode: "poker", allowBots: true, chipTable: true);
        timeProvider.Advance(TimeSpan.FromHours(2));
        var listed = service.List().Single();

        Assert.AreEqual(CoopLobbyOperationStatus.Success, created.Status);
        Assert.IsTrue(listed.IsChipTable);
        Assert.IsFalse(listed.AllowBots);
        Assert.AreEqual(0, listed.PlayerCount);
        Assert.IsTrue(service.IsChipTable(created.Lobby!.LobbyId));
        Assert.AreEqual(CoopLobbyOperationStatus.Success, service.Create(staffId, "Staff", "Outra mesa").Status);
    }

    [TestMethod]
    public void ChipTable_IsOnlyForPokerVariants()
    {
        var service = CreateService(new AdjustableTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        var truco = service.Create(Guid.NewGuid(), "Staff", "Mesa de truco", gameMode: "truco", chipTable: true);
        var omaha = service.Create(Guid.NewGuid(), "Staff", "Mesa de omaha", gameMode: "omaha", chipTable: true);

        Assert.AreEqual(CoopLobbyOperationStatus.UnsupportedGameMode, truco.Status);
        Assert.AreEqual(CoopLobbyOperationStatus.Success, omaha.Status);
    }

    [TestMethod]
    public void Close_RemovesRoomEvenWithMembersStillHeartbeating()
    {
        var service = CreateService(new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var hostId = Guid.NewGuid();
        var lobby = service.Create(hostId, "Host", "Mesa de Host").Lobby!;

        Assert.IsTrue(service.Close(lobby.LobbyId));

        Assert.IsFalse(service.Heartbeat(lobby.LobbyId, hostId));
        Assert.IsEmpty(service.List());
        Assert.IsFalse(service.Close(lobby.LobbyId));
        Assert.AreEqual(CoopLobbyOperationStatus.Success, service.Create(hostId, "Host", "Outra mesa").Status);
    }

    [TestMethod]
    public void Leave_PromotesAnotherMemberAndRemovesRoomAfterLastMemberLeaves()
    {
        var service = CreateService(new AdjustableTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var hostId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var lobby = service.Create(hostId, "Host", "Friday Night Poker").Lobby!;
        service.Join(lobby.LobbyId, memberId, "Member", CoopLobbyRole.Player);

        Assert.IsTrue(service.Leave(lobby.LobbyId, hostId));
        Assert.IsTrue(service.Get(lobby.LobbyId, memberId)?.Members[0].IsHost);
        Assert.IsTrue(service.Leave(lobby.LobbyId, memberId));
        Assert.AreEqual(0, service.Get(lobby.LobbyId, memberId)?.PlayerCount);
    }

    private static CoopLobbyService CreateService(TimeProvider timeProvider) => new(timeProvider);

    private sealed class AdjustableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan amount) => _utcNow = _utcNow.Add(amount);
    }
}
