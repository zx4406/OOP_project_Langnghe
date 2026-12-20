using LangNghe.Server.Dtos;
using LangNghe.Server.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace LangNghe.Server.Application;

/// <summary>
/// Abstraction for pushing per-player filtered views and events to connected clients.
/// Decouples RoomManager/TurnTimerService/BotRunnerService from SignalR for clean unit testing.
/// </summary>
public interface IGameBroadcaster
{
    Task SendPlayerViewAsync(string roomCode, string playerId, PlayerViewDto view, CancellationToken cancellationToken = default);
    Task SendPlayerEventsAsync(string roomCode, string playerId, IReadOnlyList<GameEventDto> events, CancellationToken cancellationToken = default);
    Task SendRoomLobbyUpdatedAsync(string roomCode, RoomLobbyDto lobby, CancellationToken cancellationToken = default);
}

public sealed class NullGameBroadcaster : IGameBroadcaster
{
    public static NullGameBroadcaster Instance { get; } = new();

    public Task SendPlayerViewAsync(string roomCode, string playerId, PlayerViewDto view, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task SendPlayerEventsAsync(string roomCode, string playerId, IReadOnlyList<GameEventDto> events, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task SendRoomLobbyUpdatedAsync(string roomCode, RoomLobbyDto lobby, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

public sealed class SignalRGameBroadcaster : IGameBroadcaster
{
    private readonly IHubContext<GameHub> _hubContext;

    public SignalRGameBroadcaster(IHubContext<GameHub> hubContext)
    {
        _hubContext = hubContext ?? throw new ArgumentNullException(nameof(hubContext));
    }

    public static string SeatGroupName(string roomCode, string playerId) =>
        $"seat:{roomCode.ToUpperInvariant()}:{playerId}";

    public static string RoomGroupName(string roomCode) =>
        $"room:{roomCode.ToUpperInvariant()}";

    public Task SendPlayerViewAsync(string roomCode, string playerId, PlayerViewDto view, CancellationToken cancellationToken = default) =>
        _hubContext.Clients
            .Group(SeatGroupName(roomCode, playerId))
            .SendAsync("PlayerViewUpdated", view, cancellationToken);

    public Task SendPlayerEventsAsync(string roomCode, string playerId, IReadOnlyList<GameEventDto> events, CancellationToken cancellationToken = default)
    {
        if (events.Count == 0)
        {
            return Task.CompletedTask;
        }

        return _hubContext.Clients
            .Group(SeatGroupName(roomCode, playerId))
            .SendAsync("GameEventsReceived", events, cancellationToken);
    }

    public Task SendRoomLobbyUpdatedAsync(string roomCode, RoomLobbyDto lobby, CancellationToken cancellationToken = default) =>
        _hubContext.Clients
            .Group(RoomGroupName(roomCode))
            .SendAsync("RoomLobbyUpdated", lobby, cancellationToken);
}
