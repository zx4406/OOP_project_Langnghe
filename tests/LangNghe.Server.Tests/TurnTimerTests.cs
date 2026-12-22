using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Messages;
using LangNghe.Server.Application;
using LangNghe.Server.Dtos;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LangNghe.Server.Tests;

public sealed class TurnTimerTests
{
    [Fact]
    public async Task TurnTimerService_UnexpiredDeadline_DispatchesZeroTimeouts()
    {
        // Arrange
        RoomManager manager = RoomFlowIntegrationTests.CreateRoomManager();
        var timerService = new TurnTimerService(manager, NullLogger<TurnTimerService>.Instance);
        RoomSessionResponseDto room = manager.CreateRoom(new CreateRoomRequestDto(
            PlayerName: "An",
            MaxPlayers: 3,
            BotCount: 2,
            AutoStart: true));

        manager.ForcePhaseDeadlineForTesting(room.RoomCode, DateTimeOffset.UtcNow.AddMinutes(5));

        // Act
        int dispatched = await timerService.ProcessExpiredTimersAsync(DateTimeOffset.UtcNow);

        // Assert
        Assert.Equal(0, dispatched);
        Assert.Equal(TurnPhase.RollFirstPlayer, manager.GetPlayerView(room.RoomCode, "p1").Phase);
    }

    [Fact]
    public async Task TurnTimerService_ExpiredRollDiceTimeout_MarksPlayerTemporarilyAwayAndAdvancesTurn()
    {
        // Arrange
        RoomManager manager = RoomFlowIntegrationTests.CreateRoomManager();
        var timerService = new TurnTimerService(manager, NullLogger<TurnTimerService>.Instance);

        RoomSessionResponseDto host = manager.CreateRoom(new CreateRoomRequestDto(
            PlayerName: "An", MaxPlayers: 3, BotCount: 0, AutoStart: false));
        manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Binh", ClanId.ThuongLai));
        manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Cuong", ClanId.ThoCa));
        manager.StartGame(host.RoomCode, "p1", fixedSeed: 9090);

        await RoomFlowIntegrationTests.AdvanceThroughSetupAsync(manager, host.RoomCode, ["p1", "p2", "p3"]);

        PlayerViewDto beforeTimeout = manager.GetPlayerView(host.RoomCode, "p1");
        Assert.Equal(TurnPhase.RollDice, beforeTimeout.Phase);
        string timedOutPlayerId = beforeTimeout.CurrentPlayerId;

        // Force deadline into the past so TurnTimerService fires TimeoutAction for RollDice
        DateTimeOffset now = DateTimeOffset.UtcNow;
        manager.ForcePhaseDeadlineForTesting(host.RoomCode, now.AddSeconds(-5));

        // Act
        int dispatched = await timerService.ProcessExpiredTimersAsync(now);

        // Assert
        Assert.Equal(1, dispatched);
        PlayerViewDto afterTimeout = manager.GetPlayerView(host.RoomCode, "p1");
        Assert.Equal(TurnPhase.RollDice, afterTimeout.Phase);
        Assert.NotEqual(timedOutPlayerId, afterTimeout.CurrentPlayerId);

        PublicPlayerDto timedOutPlayer = afterTimeout.Players.Single(p => p.Id == timedOutPlayerId);
        Assert.Equal(PlayerPresence.TemporarilyAway, timedOutPlayer.Presence);
        Assert.Equal(1, timedOutPlayer.MissedTurns);
    }

    [Fact]
    public async Task TurnTimerService_ExpiredTradeAndBuildTimeouts_AdvancePhasesCleanlyWithoutPenalty()
    {
        // Arrange
        RoomManager manager = RoomFlowIntegrationTests.CreateRoomManager();
        var timerService = new TurnTimerService(manager, NullLogger<TurnTimerService>.Instance);

        RoomSessionResponseDto host = manager.CreateRoom(new CreateRoomRequestDto(
            PlayerName: "An", MaxPlayers: 3, BotCount: 0, AutoStart: false));
        manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Binh", ClanId.ThuongLai));
        manager.JoinRoom(host.RoomCode, new JoinRoomRequestDto("Cuong", ClanId.ThoCa));
        manager.StartGame(host.RoomCode, "p1", fixedSeed: 12345);

        await RoomFlowIntegrationTests.AdvanceThroughSetupAsync(manager, host.RoomCode, ["p1", "p2", "p3"]);

        // Roll dice (if 7, handle NuocLonMove via timeout too until we reach Trade!)
        PlayerViewDto view = manager.GetPlayerView(host.RoomCode, "p1");
        string activePlayerId = view.CurrentPlayerId;
        await manager.SubmitClientActionAsync(host.RoomCode, activePlayerId, new RollDiceActionDto());

        DateTimeOffset now = DateTimeOffset.UtcNow;
        while (manager.GetPlayerView(host.RoomCode, "p1").Phase is TurnPhase.NuocLonDiscard or TurnPhase.NuocLonMove)
        {
            manager.ForcePhaseDeadlineForTesting(host.RoomCode, now.AddSeconds(-1));
            await timerService.ProcessExpiredTimersAsync(now);
        }

        Assert.Equal(TurnPhase.Trade, manager.GetPlayerView(host.RoomCode, "p1").Phase);

        // Act 1: Timeout during Trade phase -> advances to BuildAndAction (no away penalty!)
        manager.ForcePhaseDeadlineForTesting(host.RoomCode, now.AddSeconds(-1));
        int tradeDispatched = await timerService.ProcessExpiredTimersAsync(now);
        PlayerViewDto afterTradeTimeout = manager.GetPlayerView(host.RoomCode, "p1");

        Assert.Equal(1, tradeDispatched);
        Assert.Equal(TurnPhase.BuildAndAction, afterTradeTimeout.Phase);
        Assert.Equal(activePlayerId, afterTradeTimeout.CurrentPlayerId);
        Assert.Equal(PlayerPresence.Active, afterTradeTimeout.Players.Single(p => p.Id == activePlayerId).Presence);

        // Act 2: Timeout during BuildAndAction phase -> concludes turn and advances to next player's RollDice
        manager.ForcePhaseDeadlineForTesting(host.RoomCode, now.AddSeconds(-1));
        int buildDispatched = await timerService.ProcessExpiredTimersAsync(now);
        PlayerViewDto afterBuildTimeout = manager.GetPlayerView(host.RoomCode, "p1");

        // Assert 2
        Assert.Equal(1, buildDispatched);
        Assert.Equal(TurnPhase.RollDice, afterBuildTimeout.Phase);
        Assert.NotEqual(activePlayerId, afterBuildTimeout.CurrentPlayerId);
    }

    [Fact]
    public async Task StaleTimeoutAction_IsRejectedCleanlyByGameEngine()
    {
        // Arrange
        RoomManager manager = RoomFlowIntegrationTests.CreateRoomManager();
        RoomSessionResponseDto room = manager.CreateRoom(new CreateRoomRequestDto(
            PlayerName: "An", MaxPlayers: 3, BotCount: 2, AutoStart: true));

        // Room is currently in RollFirstPlayer, NOT BuildAndAction
        // Act & Assert: Submitting stale BuildAndAction TimeoutAction throws InvalidPhase
        InvalidMoveException ex = await Assert.ThrowsAsync<InvalidMoveException>(() =>
            manager.SubmitSystemActionAsync(room.RoomCode, new TimeoutAction("p1", TurnPhase.BuildAndAction)));
        Assert.Equal(ErrorCode.InvalidPhase, ex.ErrorCode);
    }
}
