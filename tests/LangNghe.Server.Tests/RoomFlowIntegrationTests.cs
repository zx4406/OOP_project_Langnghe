using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using LangNghe.AI;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;
using LangNghe.Infrastructure.Persistence;
using LangNghe.Server.Application;
using LangNghe.Server.Dtos;
using Xunit;

namespace LangNghe.Server.Tests;

public sealed class RoomFlowIntegrationTests
{
    private static readonly JsonSerializerOptions WebJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public async Task RoomLifecycle_CreateJoinStartPlayAndSaveLoad_ExecutesEndToEnd()
    {
        // Arrange
        var broadcaster = new RecordingBroadcaster();
        var repo = new InMemoryGameRepository();
        RoomManager manager = CreateRoomManager(repo, broadcaster);

        // Act 1: Create room with 0 bots (manual join flow), join 2 human players -> 3 players total
        RoomSessionResponseDto host = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Ban Lang Nghe",
            PlayerName: "An",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 3,
            BotCount: 0,
            AutoStart: false));
        RoomSessionResponseDto p2 = manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Binh", ClanId.ThuongLai));
        RoomSessionResponseDto p3 = manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Cuong", ClanId.ThoCa));

        Assert.Equal("Waiting", host.Status);
        Assert.Equal("p1", host.PlayerId);
        Assert.Equal("p2", p2.PlayerId);
        Assert.Equal("p3", p3.PlayerId);

        // Act 2: Start game with deterministic seed
        RoomSessionResponseDto started = manager.StartGame(host.RoomCode, host.PlayerId, fixedSeed: 4090);
        Assert.Equal("InGame", started.Status);
        Assert.NotNull(started.View);
        Assert.Equal(TurnPhase.RollFirstPlayer, started.View!.Phase);

        // Act 3: Advance through RollFirstPlayer and Snake-Draft Setup using ClientGameActionDto
        await AdvanceThroughSetupAsync(manager, host.RoomCode, ["p1", "p2", "p3"]);

        PlayerViewDto rollDiceView = manager.GetPlayerView(host.RoomCode, "p1");
        Assert.Equal(TurnPhase.RollDice, rollDiceView.Phase);
        string activeId = rollDiceView.CurrentPlayerId;
        string nonActiveId = new[] { "p1", "p2", "p3" }.First(id => id != activeId);

        // Act 4: Non-active player submitting RollDice must be rejected with NotYourTurn
        InvalidMoveException notTurnEx = await Assert.ThrowsAsync<InvalidMoveException>(() =>
            manager.SubmitClientActionAsync(host.RoomCode, nonActiveId, new RollDiceActionDto()));
        Assert.Equal(ErrorCode.NotYourTurn, notTurnEx.ErrorCode);

        // Act 5: Active player rolls dice -> succeeds and broadcasts per-player views
        ActionDispatchResult rollRes = await manager.SubmitClientActionAsync(host.RoomCode, activeId, new RollDiceActionDto());
        Assert.True(rollRes.Succeeded);
        Assert.Equal(3, rollRes.ViewsByPlayer.Count);
        Assert.True(broadcaster.ViewDeliveries.Count >= 3);

        // Act 6: Save & Load round-trip via RoomManager
        SaveGameResponseDto saved = manager.SaveRoom(host.RoomCode);
        RoomSessionResponseDto loaded = await manager.LoadRoomAsync(host.RoomCode, saved.SaveId, host.PlayerId);

        // Assert
        Assert.Equal(host.RoomCode, loaded.RoomCode);
        Assert.NotNull(loaded.View);
        Assert.NotNull(loaded.Lobby);
        Assert.Equal(host.PlayerId, loaded.View!.MyPlayerId);
        Assert.Equal(rollRes.ViewsByPlayer[activeId].Phase, loaded.View!.Phase);
    }

    [Fact]
    public void ClientGameActionDto_StrictlyExcludesTimeoutAction_InMetadataAndJsonDeserialization()
    {
        // Arrange
        var derivedAttrs = typeof(ClientGameActionDto)
            .GetCustomAttributes<JsonDerivedTypeAttribute>(inherit: false)
            .ToList();

        // Act & Assert 1: No derived type or discriminator references Timeout
        Assert.NotEmpty(derivedAttrs);
        Assert.DoesNotContain(derivedAttrs, a =>
            a.DerivedType.Name.Contains("Timeout", StringComparison.OrdinalIgnoreCase) ||
            (a.TypeDiscriminator?.ToString()?.Contains("Timeout", StringComparison.OrdinalIgnoreCase) ?? false));

        // Act & Assert 2: Deserializing malicious client JSON attempting to forge TimeoutAction throws JsonException
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<ClientGameActionDto>("{\"type\":\"Timeout\",\"expectedPhase\":\"RollDice\"}", WebJsonOptions));
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<ClientGameActionDto>("{\"type\":\"TimeoutAction\",\"expectedPhase\":\"RollDice\"}", WebJsonOptions));
    }

    [Fact]
    public async Task EventFilterInRoomManager_HidesOpponentPrivateHuongUocDrawDetails()
    {
        // Arrange
        var repo = new InMemoryGameRepository();
        RoomManager manager = CreateRoomManager(repo);
        RoomSessionResponseDto session = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Privacy Room",
            PlayerName: "An",
            ClanId: ClanId.LyTruong,
            MaxPlayers: 3,
            BotCount: 0,
            AutoStart: false));
        manager.JoinRoom(session.RoomCode, new JoinRoomRequestDto("Binh", ClanId.ThuongLai));
        manager.JoinRoom(session.RoomCode, new JoinRoomRequestDto("Cuong", ClanId.ThoCa));
        manager.StartGame(session.RoomCode, "p1", fixedSeed: 5150);

        await AdvanceThroughSetupAsync(manager, session.RoomCode, ["p1", "p2", "p3"]);

        // Save room, deterministically advance loaded GameState into BuildAndAction with exact HuongUoc cost (1 Lua, 1 Ca, 1 To),
        // reload via RoomManager.LoadRoomAsync, and buy a HuongUoc card via ClientGameActionDto!
        SaveGameResponseDto saved = manager.SaveRoom(session.RoomCode);
        var serializer = new GameSaveSerializer();
        GameRecord stored = repo.LoadGame(saved.SaveId)!;
        Core.Domain.GameState state = serializer.DeserializeGameState(stored.SnapshotJson);
        state.TurnState.TransitionTo(TurnPhase.Trade);
        state.TurnState.TransitionTo(TurnPhase.BuildAndAction);

        Core.Domain.Player buyer = state.GetCurrentPlayer();
        string buyerId = buyer.Id;
        if (buyer.Hand.GetRaw(ResourceType.Lua) < 1) buyer.ReceiveRaw(ResourceType.Lua, 1, state.Bank);
        if (buyer.Hand.GetRaw(ResourceType.Ca) < 1) buyer.ReceiveRaw(ResourceType.Ca, 1, state.Bank);
        if (buyer.Hand.GetRaw(ResourceType.To) < 1) buyer.ReceiveRaw(ResourceType.To, 1, state.Bank);

        GameRecord preparedRecord = stored with { SnapshotJson = serializer.SerializeGameState(state) };
        repo.SaveGame(preparedRecord);
        await manager.LoadRoomAsync(session.RoomCode, saved.SaveId);

        // Act
        ActionDispatchResult buyResult = await manager.SubmitClientActionAsync(session.RoomCode, buyerId, new BuyHuongUocActionDto());

        // Assert
        Assert.True(buyResult.Succeeded);

        string opponentId = new[] { "p1", "p2", "p3" }.First(id => id != buyerId);

        // Raw event has PrivatePayload with cardType
        GameEvent rawBuyEvent = buyResult.RawEvents.Single(e => e.Code == EventCode.HuongUocBought);
        Assert.NotNull(rawBuyEvent.PrivatePayload);
        Assert.True(rawBuyEvent.PrivatePayload!.ContainsKey("cardType"));

        // Filtered DTO for buyer retains cardType in Payload; filtered DTO for opponent MUST NOT contain cardType!
        GameEventDto buyerEventDto = buyResult.FilteredEventsByPlayer[buyerId].Single(e => e.EventCode == nameof(EventCode.HuongUocBought));
        GameEventDto opponentEventDto = buyResult.FilteredEventsByPlayer[opponentId].Single(e => e.EventCode == nameof(EventCode.HuongUocBought));

        Assert.True(buyerEventDto.Payload.ContainsKey("cardType"));
        Assert.False(opponentEventDto.Payload.ContainsKey("cardType"));
        Assert.False(opponentEventDto.Payload.ContainsKey("cardInstanceId"));

        // PlayerViewDto for buyer shows their drawn HuongUoc card; opponent's MyHand does not contain it
        Assert.Single(buyResult.ViewsByPlayer[buyerId].MyHand.HuongUoc);
        Assert.Empty(buyResult.ViewsByPlayer[opponentId].MyHand.HuongUoc);
    }

    [Fact]
    public void WaitingRoom_DefaultsToZeroBots_BlocksPrematureStart_AndAllowsExplicitHostBotManagement()
    {
        // Arrange
        RoomManager manager = CreateRoomManager();

        // Act 1: Default CreateRoomRequestDto creates a Waiting room with ONLY the human host (0 bots)
        RoomSessionResponseDto created = manager.CreateRoom(new CreateRoomRequestDto(
            RoomName: "Phòng chờ người thật",
            PlayerName: "Cường",
            ClanId: ClanId.ThoCa));

        Assert.Equal("Waiting", created.Status);
        Assert.Null(created.View);
        Assert.NotNull(created.Lobby);
        RoomSeatDto hostSeat = Assert.Single(created.Lobby!.Seats);
        Assert.False(hostSeat.IsBot);
        Assert.True(hostSeat.IsHost);

        // Act 2: Starting with only 1 player MUST fail (never silently stuff bots!)
        Assert.Throws<InvalidMoveException>(() => manager.StartGame(created.RoomCode, created.PlayerId));

        // Act 3: 1 real player joins + host explicitly adds 1 bot -> 3 seats total, then removes & re-adds bot
        manager.JoinRoom(created.RoomCode, new JoinRoomRequestDto("Minh", ClanId.ThuongLai));
        RoomLobbyDto afterAdd = manager.AddBotToRoom(created.RoomCode, created.PlayerId, new AddBotToRoomRequestDto(ClanId.LyTruong, "Kho"));
        Assert.Equal(3, afterAdd.Seats.Count);
        RoomSeatDto addedBot = afterAdd.Seats.Single(s => s.IsBot);
        Assert.Equal("Kho", addedBot.BotDifficulty);

        RoomLobbyDto? afterRemove = manager.RemoveSeatFromRoom(created.RoomCode, created.PlayerId, addedBot.PlayerId);
        Assert.NotNull(afterRemove);
        Assert.Equal(2, afterRemove!.Seats.Count);

        manager.AddBotToRoom(created.RoomCode, created.PlayerId, new AddBotToRoomRequestDto(ClanId.ChaiLuoi, "Thuong"));
        RoomSessionResponseDto started = manager.StartGame(created.RoomCode, created.PlayerId, fixedSeed: 7777);

        // Assert
        Assert.Equal("InGame", started.Status);
        Assert.NotNull(started.View);
        Assert.Equal(3, started.View!.Players.Count);
        Assert.Equal(2, started.View.Players.Count(p => !p.IsBot));
        Assert.Equal(1, started.View.Players.Count(p => p.IsBot));
    }

    internal static RoomManager CreateRoomManager(IGameRepository? repository = null, IGameBroadcaster? broadcaster = null)
    {
        GameConfig config = GameConfig.CreateDefault();
        HuongUocFactory huongUocFactory = HuongUocFactory.CreateDefault();
        BotFactory botFactory = BotFactory.CreateDefault();
        var engine = new GameEngine(GameEngine.CreateDefaultHandlers(), new ScoringService());
        var setup = new GameSetup(huongUocFactory, new Core.Algorithms.RiverGenerator());
        var viewBuilder = new ViewBuilder();
        var eventFilter = new EventFilter();
        var serializer = new GameSaveSerializer();
        var authService = new AuthService();

        return new RoomManager(
            config,
            engine,
            setup,
            huongUocFactory,
            botFactory,
            viewBuilder,
            eventFilter,
            repository ?? new InMemoryGameRepository(),
            serializer,
            authService,
            broadcaster ?? NullGameBroadcaster.Instance);
    }

    internal static async Task AdvanceThroughSetupAsync(RoomManager manager, string roomCode, string[] playerIds)
    {
        for (int guard = 0; guard < 80; guard++)
        {
            PlayerViewDto view = manager.GetPlayerView(roomCode, playerIds[0]);
            if (view.Phase is not (TurnPhase.RollFirstPlayer or TurnPhase.Setup))
            {
                return;
            }

            if (view.Phase == TurnPhase.RollFirstPlayer)
            {
                string nextPending = (view.PendingPlayers ?? []).OrderBy(id => id, StringComparer.Ordinal).First();
                await manager.SubmitClientActionAsync(roomCode, nextPending, new RollFirstPlayerActionDto());
            }
            else
            {
                PlayerViewDto activeView = manager.GetPlayerView(roomCode, view.CurrentPlayerId);
                if (activeView.ExpectingSetupRoad != true)
                {
                    string vertexId = activeView.LegalActions.LegalVertexIds[0];
                    await manager.SubmitClientActionAsync(roomCode, view.CurrentPlayerId, new SetupPlaceNhaActionDto(vertexId));
                }
                else
                {
                    string edgeId = activeView.LegalActions.LegalRoadEdgeIds[0];
                    await manager.SubmitClientActionAsync(roomCode, view.CurrentPlayerId, new SetupPlaceRoadActionDto(edgeId));
                }
            }
        }
    }

    private sealed class RecordingBroadcaster : IGameBroadcaster
    {
        public List<(string RoomCode, string PlayerId, PlayerViewDto View)> ViewDeliveries { get; } = [];
        public List<(string RoomCode, string PlayerId, IReadOnlyList<GameEventDto> Events)> EventDeliveries { get; } = [];
        public List<(string RoomCode, RoomLobbyDto Lobby)> LobbyDeliveries { get; } = [];

        public Task SendPlayerViewAsync(string roomCode, string playerId, PlayerViewDto view, CancellationToken cancellationToken = default)
        {
            ViewDeliveries.Add((roomCode, playerId, view));
            return Task.CompletedTask;
        }

        public Task SendPlayerEventsAsync(string roomCode, string playerId, IReadOnlyList<GameEventDto> events, CancellationToken cancellationToken = default)
        {
            EventDeliveries.Add((roomCode, playerId, events));
            return Task.CompletedTask;
        }

        public Task SendRoomLobbyUpdatedAsync(string roomCode, RoomLobbyDto lobby, CancellationToken cancellationToken = default)
        {
            LobbyDeliveries.Add((roomCode, lobby));
            return Task.CompletedTask;
        }
    }
}
