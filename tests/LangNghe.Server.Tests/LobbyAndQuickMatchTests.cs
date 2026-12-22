using LangNghe.AI;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Engine;
using LangNghe.Core.Views;
using LangNghe.Infrastructure.Config;
using LangNghe.Infrastructure.Persistence;
using LangNghe.Server.Application;
using LangNghe.Server.Controllers;
using LangNghe.Server.Dtos;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace LangNghe.Server.Tests;

public sealed class LobbyAndQuickMatchTests
{
    [Fact]
    public async Task ListRooms_ExcludesFinishedInGamePrivatePveAndResumedRooms_ReturnsOnlyOpenPublicWaitingRooms()
    {
        // Arrange
        var repo = new InMemoryGameRepository();
        RoomManager manager = CreateRoomManager(repo);

        // 1. Open public Waiting room (SHOULD be listed)
        RoomSessionResponseDto publicWaiting = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Ban Cong Khai",
            PlayerName: "An",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 4,
            BotCount: 0,
            AutoStart: false,
            IsPrivate: false));

        // 2. Private Waiting room (MUST NOT be listed, but joinable by code)
        RoomSessionResponseDto privateWaiting = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Ban Rieng Tu",
            PlayerName: "Binh",
            ClanId: ClanId.ThuongLai,
            MaxPlayers: 4,
            BotCount: 0,
            AutoStart: false,
            IsPrivate: true));

        // 3. PvE AutoStart room (MUST NOT be listed)
        RoomSessionResponseDto pveRoom = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Ban PvE",
            PlayerName: "Cuong",
            ClanId: ClanId.ThoCa,
            MaxPlayers: 3,
            BotCount: 2,
            AutoStart: true));

        // 4. InGame room started from public waiting (MUST disappear from ListRooms once started)
        RoomSessionResponseDto inGameRoom = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Ban Dang Dau",
            PlayerName: "Dung",
            ClanId: ClanId.ChaiLuoi,
            MaxPlayers: 3,
            BotCount: 0,
            AutoStart: false,
            IsPrivate: false));
        manager.JoinRoom(inGameRoom.RoomCode, new JoinRoomRequestDto("Giang", ClanId.TamTang));
        manager.JoinRoom(inGameRoom.RoomCode, new JoinRoomRequestDto("Huy", ClanId.LyTruong));
        manager.StartGame(inGameRoom.RoomCode, inGameRoom.PlayerId, fixedSeed: 1001);

        // Save in-game room and resume it -> Resumed room MUST NOT be listed
        SaveGameResponseDto saved = manager.SaveRoom(inGameRoom.RoomCode);
        RoomSessionResponseDto resumedRoom = manager.ResumeSavedGame(saved.SaveId);

        // 5. Finished room (2 of 3 players abandon -> Last Player Standing -> TurnPhase.Finished)
        RoomSessionResponseDto finishedRoom = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Ban Da Xong",
            PlayerName: "Khanh",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 3,
            BotCount: 0,
            AutoStart: false,
            IsPrivate: false));
        RoomSessionResponseDto finP2 = manager.JoinRoom(finishedRoom.RoomCode, new JoinRoomRequestDto("Lan", ClanId.ThuongLai));
        RoomSessionResponseDto finP3 = manager.JoinRoom(finishedRoom.RoomCode, new JoinRoomRequestDto("Minh", ClanId.ThoCa));
        manager.StartGame(finishedRoom.RoomCode, finishedRoom.PlayerId, fixedSeed: 2002);
        await manager.SubmitClientActionAsync(finishedRoom.RoomCode, finP2.PlayerId, new AbandonActionDto());
        await manager.SubmitClientActionAsync(finishedRoom.RoomCode, finP3.PlayerId, new AbandonActionDto());

        RoomLobbyDto finishedLobby = manager.GetRoomLobby(finishedRoom.RoomCode);
        Assert.Equal("Finished", finishedLobby.Status);

        // Act
        IReadOnlyList<RoomListingDto> listed = manager.ListRooms();

        // Assert: ONLY the open public Waiting room is returned
        RoomListingDto onlyRoom = Assert.Single(listed);
        Assert.Equal(publicWaiting.RoomCode, onlyRoom.Code);
        Assert.Equal("Waiting", onlyRoom.Status);
        Assert.False(onlyRoom.IsPrivate);
        Assert.Equal(1, onlyRoom.PlayersCount);

        // Verify none of the excluded rooms appear
        Assert.DoesNotContain(listed, r => r.Code == privateWaiting.RoomCode);
        Assert.DoesNotContain(listed, r => r.Code == pveRoom.RoomCode);
        Assert.DoesNotContain(listed, r => r.Code == inGameRoom.RoomCode);
        Assert.DoesNotContain(listed, r => r.Code == resumedRoom.RoomCode);
        Assert.DoesNotContain(listed, r => r.Code == finishedRoom.RoomCode);

        // Private room is still joinable directly by room code
        RoomSessionResponseDto joinedPrivate = manager.JoinRoom(privateWaiting.RoomCode, new JoinRoomRequestDto("Nam", ClanId.ThoCa));
        Assert.Equal(privateWaiting.RoomCode, joinedPrivate.RoomCode);
        Assert.True(joinedPrivate.Lobby!.IsPrivate);
        Assert.Equal(2, joinedPrivate.Lobby.Seats.Count);

        // EvictStaleFinishedRooms promptly evicts finished rooms past TTL
        int evicted = manager.EvictStaleFinishedRooms(DateTimeOffset.UtcNow.AddMinutes(6));
        Assert.True(evicted >= 1);
        Assert.False(manager.SeatExists(finishedRoom.RoomCode, finishedRoom.PlayerId));
    }

    [Fact]
    public async Task PrivateRoom_HostLeavingImmediatelyDeletesRoom_NeverLeavesGhostRoomInDirectory()
    {
        // Arrange
        RoomManager manager = CreateRoomManager();
        var controller = new RoomController(manager)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        // Case A: Create private room -> host leaves immediately -> 0 ghost rooms
        ActionResult<RoomSessionResponseDto> createRes = controller.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Phong Rieng Test",
            PlayerName: "An",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 4,
            BotCount: 0,
            AutoStart: false,
            IsPrivate: true));
        var okCreate = Assert.IsType<OkObjectResult>(createRes.Result);
        var sessionA = Assert.IsType<RoomSessionResponseDto>(okCreate.Value);

        Assert.Equal("Waiting", sessionA.Status);
        Assert.NotNull(sessionA.Lobby);
        Assert.True(sessionA.Lobby!.IsPrivate);
        Assert.Single(sessionA.Lobby.Seats);
        Assert.DoesNotContain(sessionA.Lobby.Seats, s => s.IsBot);
        Assert.Empty(manager.ListRooms());

        controller.HttpContext.Request.Headers["X-Session-Token"] = sessionA.Token;
        ActionResult<RoomLobbyDto> leaveResA = await controller.RemoveSeat(
            sessionA.RoomCode,
            sessionA.PlayerId,
            sessionA.PlayerId,
            CancellationToken.None);

        Assert.IsType<NoContentResult>(leaveResA.Result);
        Assert.False(manager.SeatExists(sessionA.RoomCode, sessionA.PlayerId));
        Assert.IsType<NotFoundObjectResult>(controller.GetRoomLobby(sessionA.RoomCode).Result);
        Assert.Throws<InvalidMoveException>(() => manager.JoinRoom(sessionA.RoomCode, new JoinRoomRequestDto("Guest", ClanId.ThuongLai)));
        Assert.Empty(manager.ListRooms());

        // Case B: Create private room + add a bot -> sole human host leaves -> room STILL deleted immediately (bots never keep ghost room alive)
        RoomSessionResponseDto sessionB = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Phong Rieng Co Bot",
            PlayerName: "Binh",
            ClanId: ClanId.ThoCa,
            MaxPlayers: 4,
            BotCount: 0,
            AutoStart: false,
            IsPrivate: true));
        manager.AddBotToRoom(sessionB.RoomCode, sessionB.PlayerId, new AddBotToRoomRequestDto(ClanId.ChaiLuoi, "Thuong"));

        controller.HttpContext.Request.Headers["X-Session-Token"] = sessionB.Token;
        ActionResult<RoomLobbyDto> leaveResB = await controller.RemoveSeat(
            sessionB.RoomCode,
            sessionB.PlayerId,
            playerId: null, // also verifies token-resolved caller when query playerId is omitted
            cancellationToken: CancellationToken.None);

        Assert.IsType<NoContentResult>(leaveResB.Result);
        Assert.False(manager.SeatExists(sessionB.RoomCode, sessionB.PlayerId));
        Assert.Empty(manager.ListRooms());
    }

    [Fact]
    public async Task QuickMatch_PairsRealHumansAutoResolvingClanCollisions_AndDeletesEmptyRoomWhenAllLeave()
    {
        // Arrange
        var broadcaster = new SpyBroadcaster();
        IReadOnlyDictionary<string, GameConfig> variants = new JsonConfigLoader().LoadVariants();
        RoomManager manager = CreateRoomManager(broadcaster: broadcaster, configVariants: variants);
        var controller = new RoomController(manager)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        // Private room & fast-variant room must NOT intercept a default quick-match player
        RoomSessionResponseDto privateRoom = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Rieng",
            PlayerName: "SecretHost",
            ClanId: ClanId.ChaiLuoi,
            IsPrivate: true));
        RoomSessionResponseDto fastRoom = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Fast Public",
            PlayerName: "FastHost",
            ClanId: ClanId.TamTang,
            ConfigVariant: "fast",
            IsPrivate: false));

        // Act 1: Player 1 clicks Quick Match (creates real public quick-match room with 0 bots)
        ActionResult<RoomSessionResponseDto> res1 = await controller.QuickMatch(
            new QuickMatchRequestDto("An", ClanId.LyTruong, MaxPlayers: 4, ConfigVariant: "default"),
            CancellationToken.None);
        var ok1 = Assert.IsType<OkObjectResult>(res1.Result);
        var p1 = Assert.IsType<RoomSessionResponseDto>(ok1.Value);

        Assert.NotEqual(privateRoom.RoomCode, p1.RoomCode);
        Assert.NotEqual(fastRoom.RoomCode, p1.RoomCode);
        Assert.Equal("Waiting", p1.Status);
        Assert.False(string.IsNullOrWhiteSpace(p1.Token));
        Assert.NotNull(p1.Lobby);
        Assert.False(p1.Lobby!.IsPrivate);
        Assert.True(p1.Lobby.IsQuickMatch);
        Assert.Single(p1.Lobby.Seats);
        Assert.All(p1.Lobby.Seats, s => Assert.False(s.IsBot));

        // Act 2: Player 2 clicks Quick Match requesting the SAME ClanId (LyTruong) -> pairs into same room with auto-picked free clan!
        ActionResult<RoomSessionResponseDto> res2 = await controller.QuickMatch(
            new QuickMatchRequestDto("Binh", ClanId.LyTruong, MaxPlayers: 4, ConfigVariant: "default"),
            CancellationToken.None);
        var ok2 = Assert.IsType<OkObjectResult>(res2.Result);
        var p2 = Assert.IsType<RoomSessionResponseDto>(ok2.Value);

        Assert.Equal(p1.RoomCode, p2.RoomCode);
        Assert.NotEqual(p1.PlayerId, p2.PlayerId);
        Assert.False(string.IsNullOrWhiteSpace(p2.Token));
        Assert.NotNull(p2.Lobby);
        Assert.Equal(2, p2.Lobby!.Seats.Count);
        Assert.All(p2.Lobby.Seats, s => Assert.False(s.IsBot));

        RoomSeatDto p1Seat = p2.Lobby.Seats.Single(s => s.PlayerId == p1.PlayerId);
        RoomSeatDto p2Seat = p2.Lobby.Seats.Single(s => s.PlayerId == p2.PlayerId);
        Assert.Equal(ClanId.LyTruong, p1Seat.ClanId);
        Assert.NotEqual(ClanId.LyTruong, p2Seat.ClanId);
        Assert.Contains(broadcaster.LobbyUpdates, u => u.RoomCode == p1.RoomCode && u.Lobby.Seats.Count == 2);

        // Act 3: Both humans leave -> room transfers host then is immediately deleted
        RoomLobbyDto? afterP1Leaves = manager.RemoveSeatFromRoom(p1.RoomCode, p1.PlayerId, p1.PlayerId);
        Assert.NotNull(afterP1Leaves);
        Assert.Equal(p2.PlayerId, afterP1Leaves!.HostPlayerId);
        Assert.Single(afterP1Leaves.Seats);

        RoomLobbyDto? afterP2Leaves = manager.RemoveSeatFromRoom(p1.RoomCode, p2.PlayerId, p2.PlayerId);
        Assert.Null(afterP2Leaves);
        Assert.False(manager.SeatExists(p1.RoomCode, p2.PlayerId));
        Assert.DoesNotContain(manager.ListRooms(), r => r.Code == p1.RoomCode);
    }

    [Fact]
    public void QuickMatch_PrefersQuickMatchRoomOverStandardPublicRoom_AndRespectsConfigVariant()
    {
        // Arrange
        IReadOnlyDictionary<string, GameConfig> variants = new JsonConfigLoader().LoadVariants();
        RoomManager manager = CreateRoomManager(configVariants: variants);

        RoomSessionResponseDto standardPublic = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Standard Public",
            PlayerName: "HostStd",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 4,
            ConfigVariant: "default",
            IsPrivate: false,
            IsQuickMatch: false));

        RoomSessionResponseDto qmDefault = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Quick Match Default",
            PlayerName: "HostQm",
            ClanId: ClanId.ThuongLai,
            MaxPlayers: 4,
            ConfigVariant: "default",
            IsPrivate: false,
            IsQuickMatch: true));

        RoomSessionResponseDto qmFast = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Quick Match Fast",
            PlayerName: "HostFast",
            ClanId: ClanId.ThoCa,
            MaxPlayers: 4,
            ConfigVariant: "fast",
            IsPrivate: false,
            IsQuickMatch: true));

        // Act
        RoomSessionResponseDto defaultJoiner = manager.QuickMatch(new QuickMatchRequestDto("Joiner1", ClanId.ChaiLuoi, 4, "default"));
        RoomSessionResponseDto fastJoiner = manager.QuickMatch(new QuickMatchRequestDto("Joiner2", ClanId.TamTang, 4, "fast"));

        // Assert
        Assert.Equal(qmDefault.RoomCode, defaultJoiner.RoomCode);
        Assert.NotEqual(standardPublic.RoomCode, defaultJoiner.RoomCode);
        Assert.Equal(qmFast.RoomCode, fastJoiner.RoomCode);
    }

    private static RoomManager CreateRoomManager(
        IGameRepository? repository = null,
        IGameBroadcaster? broadcaster = null,
        IReadOnlyDictionary<string, GameConfig>? configVariants = null)
    {
        GameConfig baseConfig = configVariants is not null && configVariants.TryGetValue("default", out GameConfig? cfg)
            ? cfg
            : GameConfig.CreateDefault();
        HuongUocFactory huongUocFactory = HuongUocFactory.CreateDefault();
        BotFactory botFactory = BotFactory.CreateDefault();
        var engine = new GameEngine(GameEngine.CreateDefaultHandlers(), new ScoringService());
        var setup = new GameSetup(huongUocFactory, new Core.Algorithms.RiverGenerator());

        return new RoomManager(
            baseConfig: baseConfig,
            engine: engine,
            setup: setup,
            huongUocFactory: huongUocFactory,
            botFactory: botFactory,
            viewBuilder: new ViewBuilder(),
            eventFilter: new EventFilter(),
            repository: repository ?? new InMemoryGameRepository(),
            serializer: new GameSaveSerializer(),
            authService: new AuthService(),
            broadcaster: broadcaster ?? NullGameBroadcaster.Instance,
            configVariants: configVariants);
    }

    private sealed class SpyBroadcaster : IGameBroadcaster
    {
        public List<(string RoomCode, RoomLobbyDto Lobby)> LobbyUpdates { get; } = [];

        public Task SendPlayerViewAsync(string roomCode, string playerId, PlayerViewDto view, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SendPlayerEventsAsync(string roomCode, string playerId, IReadOnlyList<GameEventDto> events, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SendRoomLobbyUpdatedAsync(string roomCode, RoomLobbyDto lobby, CancellationToken cancellationToken = default)
        {
            LobbyUpdates.Add((roomCode, lobby));
            return Task.CompletedTask;
        }
    }
}
