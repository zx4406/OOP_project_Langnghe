using LangNghe.Core.Common.Exceptions;
using LangNghe.Server.Application;
using LangNghe.Server.Dtos;
using Microsoft.AspNetCore.SignalR;

namespace LangNghe.Server.Hubs;

/// <summary>
/// Thin SignalR Hub at /hubs/game (GDD Section 16.5).
/// Delegates all validation and state transitions to RoomManager, returning filtered views &amp; events.
/// </summary>
public sealed class GameHub : Hub
{
    private const string PlayerIdItemKey = "LangNghe.PlayerId";
    private const string RoomCodeItemKey = "LangNghe.RoomCode";

    private readonly RoomManager _roomManager;
    private readonly ILogger<GameHub> _logger;

    public GameHub(RoomManager roomManager, ILogger<GameHub> logger)
    {
        _roomManager = roomManager ?? throw new ArgumentNullException(nameof(roomManager));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task JoinRoom(string roomCode, string playerId, string? token = null)
    {
        if (string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(playerId))
        {
            await Clients.Caller.SendAsync("ErrorReceived",
                new ServerErrorDto("InvalidAction", "Room code and player ID are required."));
            return;
        }

        string normalizedCode = roomCode.Trim().ToUpperInvariant();
        string normalizedPlayer = playerId.Trim();

        if (!_roomManager.SeatExists(normalizedCode, normalizedPlayer))
        {
            await Clients.Caller.SendAsync("ErrorReceived",
                new ServerErrorDto("NotFound", $"Seat '{normalizedPlayer}' was not found in room '{normalizedCode}'."));
            return;
        }

        if (_roomManager.IsTokenRequiredForSeat(normalizedCode, normalizedPlayer) &&
            !_roomManager.ValidateSeatSession(normalizedCode, normalizedPlayer, token))
        {
            await Clients.Caller.SendAsync("ErrorReceived",
                new ServerErrorDto("Unauthorized", "Valid session token is required to join this seat."));
            return;
        }

        await LeavePreviousGroupsIfAnyAsync();

        Context.Items[RoomCodeItemKey] = normalizedCode;
        Context.Items[PlayerIdItemKey] = normalizedPlayer;

        await Groups.AddToGroupAsync(Context.ConnectionId, SignalRGameBroadcaster.RoomGroupName(normalizedCode));
        await Groups.AddToGroupAsync(Context.ConnectionId, SignalRGameBroadcaster.SeatGroupName(normalizedCode, normalizedPlayer));

        if (_roomManager.TryGetPlayerView(normalizedCode, normalizedPlayer, out PlayerViewDto? view) && view is not null)
        {
            await Clients.Caller.SendAsync("PlayerViewUpdated", view);
        }
        else if (_roomManager.TryGetRoomLobby(normalizedCode, out RoomLobbyDto? lobby) && lobby is not null)
        {
            await Clients.Caller.SendAsync("RoomLobbyUpdated", lobby);
        }
    }

    private async Task LeavePreviousGroupsIfAnyAsync()
    {
        string? prevRoom = Context.Items.TryGetValue(RoomCodeItemKey, out object? rObj) && rObj is string rStr
            ? rStr
            : null;
        string? prevPlayer = Context.Items.TryGetValue(PlayerIdItemKey, out object? pObj) && pObj is string pStr
            ? pStr
            : null;

        if (!string.IsNullOrWhiteSpace(prevRoom))
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, SignalRGameBroadcaster.RoomGroupName(prevRoom));
            if (!string.IsNullOrWhiteSpace(prevPlayer))
            {
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, SignalRGameBroadcaster.SeatGroupName(prevRoom, prevPlayer));
            }
        }
    }

    public async Task SubmitAction(string roomCode, ClientGameActionDto action)
    {
        if (action is null)
        {
            await Clients.Caller.SendAsync("ErrorReceived",
                new ServerErrorDto("InvalidAction", "Action payload cannot be null."));
            return;
        }

        string resolvedRoom = !string.IsNullOrWhiteSpace(roomCode)
            ? roomCode.Trim().ToUpperInvariant()
            : Context.Items.TryGetValue(RoomCodeItemKey, out object? rObj) && rObj is string rStr
                ? rStr
                : string.Empty;

        string? playerId = Context.Items.TryGetValue(PlayerIdItemKey, out object? pObj) && pObj is string pStr
            ? pStr
            : null;

        if (string.IsNullOrWhiteSpace(resolvedRoom) || string.IsNullOrWhiteSpace(playerId))
        {
            await Clients.Caller.SendAsync("ErrorReceived",
                new ServerErrorDto("NotYourTurn", "You must join a room before submitting actions."));
            return;
        }

        try
        {
            await _roomManager.SubmitClientActionAsync(resolvedRoom, playerId, action);
        }
        catch (GameException ex)
        {
            await Clients.Caller.SendAsync("ErrorReceived",
                new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error processing SignalR action in room {RoomCode} for player {PlayerId}.",
                resolvedRoom, playerId);
            await Clients.Caller.SendAsync("ErrorReceived",
                new ServerErrorDto("ServerError", "An unexpected server error occurred while applying your action."));
        }
    }

    public async Task SetBotSpeed(string roomCode, int speed)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
        {
            return;
        }

        string normalizedCode = roomCode.Trim().ToUpperInvariant();
        string? joinedRoom = Context.Items.TryGetValue(RoomCodeItemKey, out object? rObj) && rObj is string rStr
            ? rStr
            : null;
        if (!string.Equals(joinedRoom, normalizedCode, StringComparison.OrdinalIgnoreCase))
        {
            await Clients.Caller.SendAsync("ErrorReceived",
                new ServerErrorDto("Unauthorized", "You must join this room before changing bot speed."));
            return;
        }

        try
        {
            await _roomManager.SetBotSpeedAsync(normalizedCode, speed);
        }
        catch (GameException ex)
        {
            await Clients.Caller.SendAsync("ErrorReceived",
                new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }
}
