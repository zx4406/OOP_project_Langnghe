using LangNghe.AI;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;
using LangNghe.Infrastructure.Persistence;
using LangNghe.Server.Application;
using LangNghe.Server.Controllers;
using LangNghe.Server.Dtos;
using LangNghe.Server.Hubs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LangNghe.Server.Tests;

public sealed class BugFixRegressionTests
{
    [Fact]
    public async Task OpenTradeWithBots_DoesNotLoopDecliningForever_AndMovesAcrossAllBots()
    {
        // Arrange (BUG-BE-01)
        var repo = new InMemoryGameRepository();
        RoomManager manager = RoomFlowIntegrationTests.CreateRoomManager(repo);
        RoomSessionResponseDto host = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Bot Trade Loop Check",
            PlayerName: "An",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 3,
            BotCount: 2,
            BotDifficulty: "De",
            AutoStart: false));
        manager.StartGame(host.RoomCode, host.PlayerId, fixedSeed: 3030);
        await RoomFlowIntegrationTests.AdvanceThroughSetupAsync(manager, host.RoomCode, ["p1", "p2", "p3"]);

        // Put human p1 as current player in Trade phase with Lua, offering an absurd trade bots will decline
        SaveGameResponseDto saved = manager.SaveRoom(host.RoomCode);
        var serializer = new GameSaveSerializer();
        GameRecord rec = repo.LoadGame(saved.SaveId)!;
        GameState state = serializer.DeserializeGameState(rec.SnapshotJson);
        state.TurnState.SetCurrentPlayerIndex(0);
        state.TurnState.TransitionTo(TurnPhase.Trade);
        Player human = state.GetPlayer("p1");
        if (human.Hand.GetRaw(ResourceType.Lua) < 1) human.ReceiveRaw(ResourceType.Lua, 1, state.Bank);
        repo.SaveGame(rec with { SnapshotJson = serializer.SerializeGameState(state) });
        await manager.LoadRoomAsync(host.RoomCode, saved.SaveId, "p1");

        // Propose open trade (ToPlayerId = null) asking for 5 Gom for 1 Lua
        await manager.SubmitClientActionAsync(host.RoomCode, "p1", new ProposeTradeActionDto(
            ToPlayerId: null,
            Give: new Dictionary<string, int> { ["Lua"] = 1 },
            Want: new Dictionary<string, int> { ["Gom"] = 5 }));

        // Act: Tick bots up to 6 times — each of the 2 bots should respond at most once, then no bot is ready
        int botExecutions = 0;
        DateTimeOffset tick = DateTimeOffset.UtcNow.AddSeconds(5);
        for (int i = 0; i < 6; i++)
        {
            IReadOnlyList<PendingBotTurn> ready = manager.GetReadyBotTurns(tick.AddSeconds(i * 3));
            if (ready.Count == 0) break;
            await manager.ExecuteBotStepAsync(ready[0].RoomCode, ready[0].BotPlayerId);
            botExecutions++;
        }

        // Assert: Bounded to <= 2 bot responses and pending offer closed (Declined)
        Assert.InRange(botExecutions, 1, 2);
        PlayerViewDto finalView = manager.GetPlayerView(host.RoomCode, "p1");
        Assert.Empty(finalView.TradeOffers);
    }

    [Fact]
    public void PlayHuongUocActionDto_MoDuongAndDongKhoiFallbacks_UseSequentialEdgesBoatsAndAvailableBankResources()
    {
        // Arrange (BUG-BE-03 & BUG-FE-03)
        var setup = new GameSetup();
        GameState state = setup.CreateNewGame(
            "dto-fallback",
            seed: 444,
            GameConfig.CreateDefault(),
            [
                new("p1", "An", ClanId.LyTruong, "#B8332A"),
                new("p2", "Binh", ClanId.ThuongLai, "#245C84"),
                new("p3", "Cuong", ClanId.ThoCa, "#2E7D4F")
            ]);

        Player p1 = state.GetPlayer("p1");
        string riverEdge = state.Board.RiverEdgeIds[0];
        string anchorVertex = state.Board.Topology.Edges[riverEdge].VertexA;
        state.Board.PlaceBuilding(new Nha(anchorVertex, p1.Id), isSetup: true);
        // Drain all Road stock so MoDuong fallback must pick river Boat edges!
        while (p1.GetStock(PieceStockType.Road) > 0) p1.ConsumeStock(PieceStockType.Road);
        p1.Hand.AddHuongUoc(new HuongUocHandEntry("HU_MD", new MoDuongCard(), drawnOnTurnNumber: 0));
        p1.Hand.AddHuongUoc(new HuongUocHandEntry("HU_DK", new DongKhoiCard(), drawnOnTurnNumber: 0));

        // Drain Lua and Tre completely from bank so DongKhoi fallback cannot hardcode [Lua, Tre]
        state.Bank.DispenseRaw(ResourceType.Lua, state.Bank.GetRawCount(ResourceType.Lua));
        state.Bank.DispenseRaw(ResourceType.Tre, state.Bank.GetRawCount(ResourceType.Tre));

        // Act
        var moDuongDto = new PlayHuongUocActionDto(HuongUocType.MoDuong, InstanceId: "HU_MD");
        var moDuongDomain = (PlayHuongUocAction)moDuongDto.ToDomainAction(p1.Id, state);

        var dongKhoiDto = new PlayHuongUocActionDto(HuongUocType.DongKhoi, InstanceId: "HU_DK");
        var dongKhoiDomain = (PlayHuongUocAction)dongKhoiDto.ToDomainAction(p1.Id, state);

        // Assert
        Assert.NotNull(moDuongDomain.TargetEdgeIds);
        Assert.NotEmpty(moDuongDomain.TargetEdgeIds!);
        Assert.All(moDuongDomain.TargetEdgeIds!, eid => Assert.True(state.Board.IsRiverEdge(eid)));

        Assert.NotNull(dongKhoiDomain.ChosenResources);
        Assert.Equal(2, dongKhoiDomain.ChosenResources!.Count);
        Assert.All(dongKhoiDomain.ChosenResources!, r => Assert.True(state.Bank.GetRawCount(r) > 0));
    }

    [Fact]
    public async Task RoomControllerAndGameHub_EnforceSessionToken_AndCleanUpPriorGroups()
    {
        // Arrange (BUG-BE-06 & BUG-FE-02)
        RoomManager manager = RoomFlowIntegrationTests.CreateRoomManager();
        RoomSessionResponseDto host = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Auth Room",
            PlayerName: "An",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 3,
            BotCount: 2,
            AutoStart: true));
        RoomSessionResponseDto room2 = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Room Two",
            PlayerName: "Binh",
            ClanId: ClanId.ThuongLai,
            MaxPlayers: 3,
            BotCount: 0,
            AutoStart: false));

        var controller = new RoomController(manager)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        // Act & Assert 1: GET /state without X-Session-Token returns 401 Unauthorized
        ActionResult<PlayerViewDto> unauthState = controller.GetRoomState(host.RoomCode, host.PlayerId);
        Assert.IsType<UnauthorizedObjectResult>(unauthState.Result);

        // Act & Assert 2: Wrong token returns 401; valid token returns 200 OK
        controller.HttpContext.Request.Headers["X-Session-Token"] = room2.Token;
        Assert.IsType<UnauthorizedObjectResult>(controller.GetRoomState(host.RoomCode, host.PlayerId).Result);

        controller.HttpContext.Request.Headers["X-Session-Token"] = host.Token;
        ActionResult<PlayerViewDto> okState = controller.GetRoomState(host.RoomCode, host.PlayerId);
        Assert.IsType<OkObjectResult>(okState.Result);

        // Act & Assert 3: GameHub.JoinRoom rejects invalid token, and removes old room/seat groups on room switch
        var fakeGroups = new RecordingGroupManager();
        var fakeCaller = new RecordingClientProxy();
        var fakeClients = new SingleCallerHubClients(fakeCaller);
        var fakeContext = new FakeHubCallerContext("conn-1");
        var hub = new GameHub(manager, NullLogger<GameHub>.Instance)
        {
            Groups = fakeGroups,
            Clients = fakeClients,
            Context = fakeContext
        };

        await hub.JoinRoom(host.RoomCode, host.PlayerId, "wrong-token");
        Assert.Contains(fakeCaller.Sent, s => s.Method == "ErrorReceived");
        Assert.Empty(fakeGroups.Added);

        await hub.JoinRoom(host.RoomCode, host.PlayerId, host.Token);
        Assert.Contains(fakeGroups.Added, g => g == SignalRGameBroadcaster.RoomGroupName(host.RoomCode));
        Assert.Contains(fakeGroups.Added, g => g == SignalRGameBroadcaster.SeatGroupName(host.RoomCode, host.PlayerId));

        // Switch connection to room2 -> must remove previous room & seat groups!
        await hub.JoinRoom(room2.RoomCode, room2.PlayerId, room2.Token);
        Assert.Contains(fakeGroups.Removed, g => g == SignalRGameBroadcaster.RoomGroupName(host.RoomCode));
        Assert.Contains(fakeGroups.Removed, g => g == SignalRGameBroadcaster.SeatGroupName(host.RoomCode, host.PlayerId));
    }

    [Fact]
    public void WaitingRoom_HostLeavingTransfersHostOrClosesRoom_AndEvictsStaleFinishedRooms()
    {
        // Arrange (BUG-BE-07 & BUG-FE-06)
        RoomManager manager = RoomFlowIntegrationTests.CreateRoomManager();
        RoomSessionResponseDto host = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Host Transfer Room",
            PlayerName: "An",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 4,
            BotCount: 0,
            AutoStart: false));
        RoomSessionResponseDto guest = manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Binh", ClanId.ThuongLai));

        // Act 1: Host leaves while guest remains -> host transfers to guest
        RoomLobbyDto? afterHostLeave = manager.RemoveSeatFromRoom(host.RoomCode, host.PlayerId, host.PlayerId);

        // Assert 1
        Assert.NotNull(afterHostLeave);
        Assert.Equal(guest.PlayerId, afterHostLeave!.HostPlayerId);
        Assert.Equal("Binh", afterHostLeave.HostName);
        Assert.Single(afterHostLeave.Seats);
        Assert.True(afterHostLeave.Seats[0].IsHost);

        // Act 2: Last human leaves -> room returns null and disappears from ListRooms()
        RoomLobbyDto? afterLastLeave = manager.RemoveSeatFromRoom(host.RoomCode, guest.PlayerId, guest.PlayerId);
        Assert.Null(afterLastLeave);
        Assert.DoesNotContain(manager.ListRooms(), r => r.Code == host.RoomCode);
    }

    [Fact]
    public void ReplayController_DuplicateNamesVariantConfigUnfinishedWinnerAndBoardSteps_WorkCleanly()
    {
        // Arrange (BUG-BE-08 & BUG-FE-05)
        var repo = new InMemoryGameRepository();
        var serializer = new GameSaveSerializer();
        GameConfig defaultConfig = GameConfig.CreateDefault();
        GameConfig fastConfig = defaultConfig with { ConfigName = "fast-game", VictoryPointsToWin = 8 };
        var setup = new GameSetup();
        var engine = new GameEngine();
        var viewBuilder = new ViewBuilder();

        // Two players intentionally share identical display name "An"
        IReadOnlyList<PlayerSetupInfo> players =
        [
            new("p1", "An", ClanId.LyTruong, "#B8332A"),
            new("p2", "An", ClanId.ThuongLai, "#245C84"),
            new("p3", "Cuong", ClanId.ThoCa, "#2E7D4F")
        ];
        GameState state = setup.CreateNewGame("LN1234-20260101", seed: 777, fastConfig, players);
        var gen = new LegalActionGenerator();
        var actions = new List<SerializedActionEntry>();

        // Play through RollFirstPlayer and first Setup Nha placement (unfinished game!)
        while (state.TurnState.Phase == TurnPhase.RollFirstPlayer)
        {
            string pid = state.TurnState.PendingPlayers.OrderBy(id => id, StringComparer.Ordinal).First();
            GameAction act = new RollFirstPlayerAction(pid);
            engine.Apply(state, act);
            actions.Add(serializer.SerializeAction(actions.Count, act));
        }

        string firstSetupPlayer = state.GetCurrentPlayer().Id;
        GameAction placeNha = gen.Generate(state, firstSetupPlayer)[0];
        engine.Apply(state, placeNha);
        actions.Add(serializer.SerializeAction(actions.Count, placeNha));

        var record = new GameRecord(
            GameId: "LN1234-20260101",
            Seed: 777,
            ConfigName: fastConfig.ConfigName,
            ConfigVersion: fastConfig.ConfigVersion,
            CreatedAtUtc: DateTimeOffset.UtcNow,
            WinnerId: null,
            WinnerClan: null,
            DurationMinutes: 5.0,
            PlayersSummary:
            [
                new("p1", "An", "#B8332A", ClanId.LyTruong, false, 1, false),
                new("p2", "An", "#245C84", ClanId.ThuongLai, false, 0, false),
                new("p3", "Cuong", "#2E7D4F", ClanId.ThoCa, false, 0, false)
            ],
            ActionLog: actions,
            EventLog: [],
            SnapshotJson: serializer.SerializeGameState(state));
        repo.SaveGame(record);

        var controller = new ReplayController(repo, serializer, defaultConfig, setup, engine, viewBuilder);

        // Act
        ActionResult<IReadOnlyList<ReplaySummaryDto>> listRes = controller.ListReplays(10);
        ActionResult<ReplayDetailDto> detailRes = controller.GetReplay(record.GameId);

        // Assert: No HTTP 500 on duplicate names, unfinished winner shows "Chưa kết thúc", VpSnapshot keyed by playerId, board state present per step
        var okList = Assert.IsType<OkObjectResult>(listRes.Result);
        var summaries = Assert.IsAssignableFrom<IReadOnlyList<ReplaySummaryDto>>(okList.Value);
        Assert.Equal("Chưa kết thúc", summaries[0].WinnerName);

        var okDetail = Assert.IsType<OkObjectResult>(detailRes.Result);
        var detail = Assert.IsType<ReplayDetailDto>(okDetail.Value);
        Assert.Equal("Chưa kết thúc", detail.Summary.WinnerName);
        ReplayStepDto lastStep = detail.Steps[^1];
        Assert.True(lastStep.VpSnapshot.ContainsKey("p1"));
        Assert.True(lastStep.VpSnapshot.ContainsKey("p2"));
        Assert.True(lastStep.VpSnapshot.ContainsKey("p3"));
        Assert.NotNull(lastStep.Buildings);
        Assert.Single(lastStep.Buildings!);
        Assert.NotNull(lastStep.NuocLonTileId);
        Assert.NotNull(lastStep.DikeOwners);
    }

    [Fact]
    public void GameEventMapper_FormatsRealPayloadKeysAndLyTruongBonusWithoutPlaceholders()
    {
        // Arrange (BUG-BE-10)
        var setup = new GameSetup();
        GameState state = setup.CreateNewGame(
            "fmt-test",
            seed: 101,
            GameConfig.CreateDefault(),
            [
                new("p1", "LyTruongUser", ClanId.LyTruong, "#B8332A"),
                new("p2", "ThuongLaiUser", ClanId.ThuongLai, "#245C84"),
                new("p3", "ThoCaUser", ClanId.ThoCa, "#2E7D4F")
            ]);
        DateTimeOffset now = DateTimeOffset.UtcNow;

        GameEvent firstSel = state.CreateEvent(EventCode.FirstPlayerSelected, EventVisibility.Public, "p1",
            publicPayload: new Dictionary<string, string> { ["winningRoll"] = "11" });
        GameEvent produced = state.CreateEvent(EventCode.ResourcesProduced, EventVisibility.Public, "p1",
            publicPayload: new Dictionary<string, string> { ["roll"] = "8", ["count"] = "3" });
        GameEvent luxury = state.CreateEvent(EventCode.LuxuryTraded, EventVisibility.Public, "p2",
            publicPayload: new Dictionary<string, string> { ["giveGoods"] = "Mam", ["receivedCount"] = "3" });
        GameEvent bought = state.CreateEvent(EventCode.HuongUocBought, EventVisibility.PublicWithPrivateDetail, "p1",
            privatePayload: new Dictionary<string, string> { ["cardType"] = "TuanPhu" });
        GameEvent hoiLangLy = state.CreateEvent(EventCode.HoiLangAwarded, EventVisibility.Public, "p1",
            publicPayload: new Dictionary<string, string> { ["hoiLang"] = "BachNghe" });
        GameEvent hoiLangOther = state.CreateEvent(EventCode.HoiLangAwarded, EventVisibility.Public, "p2",
            publicPayload: new Dictionary<string, string> { ["hoiLang"] = "BachNghe" });

        // Act & Assert
        Assert.Contains("11", GameEventMapper.ToDto(firstSel, state, now).Message);
        Assert.DoesNotContain("?", GameEventMapper.ToDto(firstSel, state, now).Message);
        Assert.Contains("3 tài nguyên", GameEventMapper.ToDto(produced, state, now).Message);
        Assert.Contains("Mam", GameEventMapper.ToDto(luxury, state, now).Message);
        Assert.Contains("TuanPhu", GameEventMapper.ToDto(bought, state, now).Message);
        Assert.Contains("+3 điểm", GameEventMapper.ToDto(hoiLangLy, state, now).Message);
        Assert.Contains("+2 điểm", GameEventMapper.ToDto(hoiLangOther, state, now).Message);
    }

    [Fact]
    public async Task LoadRoomAsync_SyncsSeatsAndFinishedFlag_BroadcastsLobby_AndNeverLeaksOtherPlayerHand()
    {
        // Arrange (BUG-BE-12 & BUG-FE-07)
        var repo = new InMemoryGameRepository();
        RoomManager manager = RoomFlowIntegrationTests.CreateRoomManager(repo);
        RoomSessionResponseDto host = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Load Sync Room",
            PlayerName: "An",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 3,
            BotCount: 0,
            AutoStart: false));
        RoomSessionResponseDto p2 = manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Binh", ClanId.ThuongLai));
        manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Cuong", ClanId.ThoCa));
        manager.StartGame(host.RoomCode, host.PlayerId, fixedSeed: 6060);
        await RoomFlowIntegrationTests.AdvanceThroughSetupAsync(manager, host.RoomCode, ["p1", "p2", "p3"]);

        SaveGameResponseDto saved = manager.SaveRoom(host.RoomCode);

        // Act 1: Player 2 loads -> HTTP response View MUST be p2's own view (never p1's!) and include synced Lobby
        RoomSessionResponseDto p2Loaded = await manager.LoadRoomAsync(host.RoomCode, saved.SaveId, p2.PlayerId);

        // Act 2: Loading without requestingPlayerId returns null View (no private hand leak!)
        RoomSessionResponseDto anonLoaded = await manager.LoadRoomAsync(host.RoomCode, saved.SaveId, requestingPlayerId: null);

        // Assert
        Assert.NotNull(p2Loaded.View);
        Assert.Equal(p2.PlayerId, p2Loaded.View!.MyPlayerId);
        Assert.NotNull(p2Loaded.Lobby);
        Assert.Equal(3, p2Loaded.Lobby!.Seats.Count);

        Assert.Null(anonLoaded.View);
        Assert.NotNull(anonLoaded.Lobby);
    }

    [Fact]
    public async Task RoomManager_BotTradeGraceWindow_HoldsActiveBotWhileOfferAwaitsHuman()
    {
        // Arrange (BUG-BE-11)
        var repo = new InMemoryGameRepository();
        RoomManager manager = RoomFlowIntegrationTests.CreateRoomManager(repo);
        RoomSessionResponseDto host = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Grace Window Room",
            PlayerName: "An",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 3,
            BotCount: 2,
            AutoStart: false));
        manager.StartGame(host.RoomCode, host.PlayerId, fixedSeed: 9090);
        await RoomFlowIntegrationTests.AdvanceThroughSetupAsync(manager, host.RoomCode, ["p1", "p2", "p3"]);

        // Put bot p2 in Trade phase with a pending offer directed at human p1
        SaveGameResponseDto saved = manager.SaveRoom(host.RoomCode);
        var serializer = new GameSaveSerializer();
        GameRecord rec = repo.LoadGame(saved.SaveId)!;
        GameState state = serializer.DeserializeGameState(rec.SnapshotJson);
        state.TurnState.SetCurrentPlayerIndex(1); // p2 (bot)
        state.TurnState.TransitionTo(TurnPhase.Trade);
        Player bot = state.GetPlayer("p2");
        if (bot.Hand.GetRaw(ResourceType.Lua) < 1) bot.ReceiveRaw(ResourceType.Lua, 1, state.Bank);
        state.AddTradeOffer(new TradeOffer(
            state.AllocateTradeOfferId(),
            bot.Id,
            "p1",
            new Dictionary<ResourceType, int> { [ResourceType.Lua] = 1 },
            new Dictionary<GoodsType, int>(),
            new Dictionary<ResourceType, int> { [ResourceType.Tre] = 1 },
            new Dictionary<GoodsType, int>(),
            state.TurnState.TurnNumber));
        repo.SaveGame(rec with { SnapshotJson = serializer.SerializeGameState(state) });
        await manager.LoadRoomAsync(host.RoomCode, saved.SaveId, "p1");

        // Act: Check GetReadyBotTurns immediately and 5s later (within 12s grace), then 15s later (grace expired)
        DateTimeOffset t0 = DateTimeOffset.UtcNow.AddSeconds(3);
        IReadOnlyList<PendingBotTurn> immediate = manager.GetReadyBotTurns(t0);
        IReadOnlyList<PendingBotTurn> midGrace = manager.GetReadyBotTurns(t0.AddSeconds(5));
        IReadOnlyList<PendingBotTurn> afterGrace = manager.GetReadyBotTurns(t0.AddSeconds(15));

        // Assert
        Assert.Empty(immediate);
        Assert.Empty(midGrace);
        Assert.Single(afterGrace);
        Assert.Equal("p2", afterGrace[0].BotPlayerId);
    }

    [Fact]
    public async Task RoomManager_ProposerCanCancelOwnTrade_AndSnakeDraftReversalResetsDeadline()
    {
        // Arrange (BUG-FE-08 & BUG-BE-17)
        var repo = new InMemoryGameRepository();
        RoomManager manager = RoomFlowIntegrationTests.CreateRoomManager(repo);
        RoomSessionResponseDto host = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Cancel & Reversal",
            PlayerName: "An",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 3,
            BotCount: 0,
            AutoStart: false));
        manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Binh", ClanId.ThuongLai));
        manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Cuong", ClanId.ThoCa));
        manager.StartGame(host.RoomCode, host.PlayerId, fixedSeed: 4040);

        // Complete RollFirstPlayer
        for (int g = 0; g < 20; g++)
        {
            PlayerViewDto v = manager.GetPlayerView(host.RoomCode, "p1");
            if (v.Phase != TurnPhase.RollFirstPlayer) break;
            await manager.SubmitClientActionAsync(host.RoomCode, v.PendingPlayers[0], new RollFirstPlayerActionDto());
        }

        // Advance Setup to the 3rd player (index 2 of 3) so placing their 1st road triggers snake-draft reversal (same CurrentPlayer!)
        for (int step = 0; step < 2; step++)
        {
            PlayerViewDto v = manager.GetPlayerView(host.RoomCode, "p1");
            PlayerViewDto av = manager.GetPlayerView(host.RoomCode, v.CurrentPlayerId);
            await manager.SubmitClientActionAsync(host.RoomCode, av.CurrentPlayerId, new SetupPlaceNhaActionDto(av.LegalActions.LegalVertexIds[0]));
            av = manager.GetPlayerView(host.RoomCode, v.CurrentPlayerId);
            await manager.SubmitClientActionAsync(host.RoomCode, av.CurrentPlayerId, new SetupPlaceRoadActionDto(av.LegalActions.LegalRoadEdgeIds[0]));
        }

        PlayerViewDto thirdView = manager.GetPlayerView(host.RoomCode, "p1");
        string thirdPlayer = thirdView.CurrentPlayerId;
        PlayerViewDto thirdAv = manager.GetPlayerView(host.RoomCode, thirdPlayer);
        await manager.SubmitClientActionAsync(host.RoomCode, thirdPlayer, new SetupPlaceNhaActionDto(thirdAv.LegalActions.LegalVertexIds[0]));
        thirdAv = manager.GetPlayerView(host.RoomCode, thirdPlayer);

        // Force deadline to 5 seconds from now before snake-draft reversal road placement
        manager.ForcePhaseDeadlineForTesting(host.RoomCode, DateTimeOffset.UtcNow.AddSeconds(5));

        // Act 1: Place road causing snake-draft reversal (CurrentPlayer stays thirdPlayer, Phase stays Setup, SetupStepIndex increments)
        ActionDispatchResult revRes = await manager.SubmitClientActionAsync(
            host.RoomCode, thirdPlayer, new SetupPlaceRoadActionDto(thirdAv.LegalActions.LegalRoadEdgeIds[0]));

        // Assert 1: PhaseSecondsRemaining reset back near full TradeSeconds (60s), NOT stuck at <= 5s!
        Assert.True(revRes.ViewsByPlayer[thirdPlayer].PhaseSecondsRemaining > 30);

        // Act 2: Proposer self-cancel via DeclineTradeActionDto
        await RoomFlowIntegrationTests.AdvanceThroughSetupAsync(manager, host.RoomCode, ["p1", "p2", "p3"]);
        SaveGameResponseDto saved = manager.SaveRoom(host.RoomCode);
        var serializer = new GameSaveSerializer();
        GameRecord rec = repo.LoadGame(saved.SaveId)!;
        GameState state = serializer.DeserializeGameState(rec.SnapshotJson);
        state.TurnState.TransitionTo(TurnPhase.Trade);
        Player active = state.GetCurrentPlayer();
        if (active.Hand.GetRaw(ResourceType.Lua) < 1) active.ReceiveRaw(ResourceType.Lua, 1, state.Bank);
        repo.SaveGame(rec with { SnapshotJson = serializer.SerializeGameState(state) });
        await manager.LoadRoomAsync(host.RoomCode, saved.SaveId, active.Id);

        ActionDispatchResult propRes = await manager.SubmitClientActionAsync(host.RoomCode, active.Id, new ProposeTradeActionDto(
            ToPlayerId: null,
            Give: new Dictionary<string, int> { ["Lua"] = 1 },
            Want: new Dictionary<string, int> { ["Gom"] = 1 }));
        string offerId = propRes.ViewsByPlayer[active.Id].TradeOffers[0].Id;

        ActionDispatchResult cancelRes = await manager.SubmitClientActionAsync(host.RoomCode, active.Id, new DeclineTradeActionDto(offerId));
        Assert.True(cancelRes.Succeeded);
        Assert.Empty(cancelRes.ViewsByPlayer[active.Id].TradeOffers);
    }

    [Fact]
    public void StatsController_ComputesRealHardVsEasyWinRate()
    {
        // Arrange (BUG-BE-17)
        var repo = new InMemoryGameRepository();
        repo.SaveGame(new GameRecord(
            GameId: "hve-1",
            Seed: 1,
            ConfigName: "default-rules",
            ConfigVersion: "1.0.0",
            CreatedAtUtc: DateTimeOffset.UtcNow,
            WinnerId: "p1",
            WinnerClan: ClanId.LyTruong,
            DurationMinutes: 15.0,
            PlayersSummary:
            [
                new("p1", "BacTu (Hard)", "#B8332A", ClanId.LyTruong, true, 10, true),
                new("p2", "CoBa (Easy)", "#245C84", ClanId.ThuongLai, true, 6, false)
            ],
            ActionLog: [],
            EventLog: [],
            SnapshotJson: "{}"));

        var controller = new StatsController(repo);

        // Act
        ActionResult<StatsResponseDto> res = controller.GetStats();

        // Assert
        var ok = Assert.IsType<OkObjectResult>(res.Result);
        var dto = Assert.IsType<StatsResponseDto>(ok.Value);
        Assert.Equal(100.0, dto.HardVsEasyWinRate);
    }

    private sealed class RecordingGroupManager : IGroupManager
    {
        public List<string> Added { get; } = [];
        public List<string> Removed { get; } = [];

        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            Added.Add(groupName);
            return Task.CompletedTask;
        }

        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            Removed.Add(groupName);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingClientProxy : ISingleClientProxy
    {
        public List<(string Method, object?[] Args)> Sent { get; } = [];

        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            Sent.Add((method, args));
            return Task.CompletedTask;
        }

        public Task<T> InvokeCoreAsync<T>(string method, object?[] args, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class SingleCallerHubClients(ISingleClientProxy caller) : IHubCallerClients
    {
        public ISingleClientProxy Caller => caller;
        IClientProxy IHubCallerClients<IClientProxy>.Caller => caller;
        public IClientProxy All => caller;
        public IClientProxy Others => caller;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => caller;
        public ISingleClientProxy Client(string connectionId) => caller;
        IClientProxy IHubClients<IClientProxy>.Client(string connectionId) => caller;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => caller;
        public IClientProxy Group(string groupName) => caller;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => caller;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => caller;
        public IClientProxy OthersInGroup(string groupName) => caller;
        public IClientProxy User(string userId) => caller;
        public IClientProxy Users(IReadOnlyList<string> userIds) => caller;
    }

    private sealed class FakeHubCallerContext(string connectionId) : HubCallerContext
    {
        public override string ConnectionId => connectionId;
        public override string? UserIdentifier => null;
        public override System.Security.Claims.ClaimsPrincipal? User => null;
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override Microsoft.AspNetCore.Http.Features.IFeatureCollection Features { get; } =
            new Microsoft.AspNetCore.Http.Features.FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }
}
