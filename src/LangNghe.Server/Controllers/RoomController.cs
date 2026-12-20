using LangNghe.Core.Common.Exceptions;
using LangNghe.Server.Application;
using LangNghe.Server.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace LangNghe.Server.Controllers;

[ApiController]
[Route("api/rooms")]
public sealed class RoomController : ControllerBase
{
    private const string SessionTokenHeader = "X-Session-Token";

    private readonly RoomManager _roomManager;

    public RoomController(RoomManager roomManager)
    {
        _roomManager = roomManager ?? throw new ArgumentNullException(nameof(roomManager));
    }

    private string? GetSessionToken() =>
        Request?.Headers.TryGetValue(SessionTokenHeader, out var values) == true
            ? values.FirstOrDefault()
            : null;

    private bool IsSeatAuthorized(string roomCode, string playerId) =>
        !_roomManager.IsTokenRequiredForSeat(roomCode, playerId) ||
        _roomManager.ValidateSeatSession(roomCode, playerId, GetSessionToken());

    [HttpGet]
    public ActionResult<IReadOnlyList<RoomListingDto>> ListRooms() =>
        Ok(_roomManager.ListRooms());

    [HttpPost]
    public ActionResult<RoomSessionResponseDto> CreateRoom([FromBody] CreateRoomRequestDto? request)
    {
        try
        {
            RoomSessionResponseDto session = _roomManager.CreateRoom(request ?? new CreateRoomRequestDto());
            return Ok(session);
        }
        catch (GameException ex)
        {
            return BadRequest(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }

    [HttpPost("quick-match")]
    public async Task<ActionResult<RoomSessionResponseDto>> QuickMatch(
        [FromBody] QuickMatchRequestDto? request,
        CancellationToken cancellationToken)
    {
        try
        {
            RoomSessionResponseDto session = _roomManager.QuickMatch(request ?? new QuickMatchRequestDto());
            await _roomManager.BroadcastRoomLobbyAsync(session.RoomCode, cancellationToken);
            return Ok(session);
        }
        catch (GameException ex)
        {
            return BadRequest(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }

    [HttpGet("{code}/lobby")]
    public ActionResult<RoomLobbyDto> GetRoomLobby(string code)
    {
        try
        {
            return Ok(_roomManager.GetRoomLobby(code));
        }
        catch (GameException ex)
        {
            return NotFound(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }

    [HttpPost("{code}/join")]
    public async Task<ActionResult<RoomSessionResponseDto>> JoinRoom(
        string code,
        [FromBody] JoinRoomRequestDto? request,
        CancellationToken cancellationToken)
    {
        try
        {
            RoomSessionResponseDto session = _roomManager.JoinRoom(code, request ?? new JoinRoomRequestDto());
            await _roomManager.BroadcastRoomLobbyAsync(session.RoomCode, cancellationToken);
            return Ok(session);
        }
        catch (GameException ex)
        {
            return BadRequest(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }

    [HttpPost("{code}/bots")]
    public async Task<ActionResult<RoomLobbyDto>> AddBot(
        string code,
        [FromQuery] string playerId,
        [FromBody] AddBotToRoomRequestDto? request,
        CancellationToken cancellationToken)
    {
        if (!IsSeatAuthorized(code, playerId))
        {
            return Unauthorized(new ServerErrorDto("Unauthorized", "Valid X-Session-Token header is required."));
        }

        try
        {
            RoomLobbyDto lobby = _roomManager.AddBotToRoom(code, playerId, request);
            await _roomManager.BroadcastRoomLobbyAsync(lobby.RoomCode, cancellationToken);
            return Ok(lobby);
        }
        catch (GameException ex)
        {
            return BadRequest(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }

    [HttpDelete("{code}/seats/{targetPlayerId}")]
    public async Task<ActionResult<RoomLobbyDto>> RemoveSeat(
        string code,
        string targetPlayerId,
        [FromQuery] string? playerId = null,
        CancellationToken cancellationToken = default)
    {
        string? resolvedPlayerId = playerId;
        string? token = GetSessionToken();
        if (!string.IsNullOrWhiteSpace(resolvedPlayerId))
        {
            if (!IsSeatAuthorized(code, resolvedPlayerId))
            {
                return Unauthorized(new ServerErrorDto("Unauthorized", "Valid X-Session-Token header is required."));
            }
        }
        else if (_roomManager.TryResolveSeatFromToken(code, token, out string? tokenPlayerId))
        {
            resolvedPlayerId = tokenPlayerId;
        }
        else
        {
            return Unauthorized(new ServerErrorDto("Unauthorized", "Valid X-Session-Token header is required."));
        }

        try
        {
            RoomLobbyDto? lobby = _roomManager.RemoveSeatFromRoom(code, resolvedPlayerId!, targetPlayerId);
            if (lobby is null)
            {
                return NoContent();
            }

            await _roomManager.BroadcastRoomLobbyAsync(lobby.RoomCode, cancellationToken);
            return Ok(lobby);
        }
        catch (GameException ex)
        {
            return BadRequest(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }

    [HttpPost("{code}/start")]
    public async Task<ActionResult<RoomSessionResponseDto>> StartRoom(
        string code,
        [FromQuery] string? playerId = null,
        [FromQuery] bool fillWithBots = false,
        CancellationToken cancellationToken = default)
    {
        string? resolvedPlayerId = playerId;
        string? token = GetSessionToken();
        if (!string.IsNullOrWhiteSpace(resolvedPlayerId))
        {
            if (!IsSeatAuthorized(code, resolvedPlayerId))
            {
                return Unauthorized(new ServerErrorDto("Unauthorized", "Valid X-Session-Token header is required."));
            }
        }
        else if (_roomManager.TryResolveSeatFromToken(code, token, out string? tokenPlayerId))
        {
            resolvedPlayerId = tokenPlayerId;
        }
        else if (_roomManager.HasHumanSessionInRoom(code))
        {
            return Unauthorized(new ServerErrorDto("Unauthorized", "Valid X-Session-Token header is required to start this room."));
        }

        try
        {
            RoomSessionResponseDto session = _roomManager.StartGame(code, resolvedPlayerId, fillWithBots: fillWithBots);
            await _roomManager.BroadcastAllPlayerViewsAsync(session.RoomCode, cancellationToken);
            return Ok(session);
        }
        catch (GameException ex)
        {
            return BadRequest(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }

    [HttpGet("{code}/state")]
    public ActionResult<PlayerViewDto> GetRoomState(string code, [FromQuery] string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
        {
            return BadRequest(new ServerErrorDto("InvalidAction", "Query parameter 'playerId' is required."));
        }

        if (!IsSeatAuthorized(code, playerId))
        {
            return Unauthorized(new ServerErrorDto("Unauthorized", "Valid X-Session-Token header is required to inspect this seat."));
        }

        try
        {
            PlayerViewDto view = _roomManager.GetPlayerView(code, playerId);
            return Ok(view);
        }
        catch (GameException ex)
        {
            return NotFound(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }

    [HttpPost("{code}/save")]
    public ActionResult<SaveGameResponseDto> SaveRoom(string code, [FromQuery] string? playerId = null)
    {
        string? token = GetSessionToken();
        if (!string.IsNullOrWhiteSpace(playerId))
        {
            if (!IsSeatAuthorized(code, playerId))
            {
                return Unauthorized(new ServerErrorDto("Unauthorized", "Valid X-Session-Token header is required."));
            }
        }
        else if (_roomManager.HasHumanSessionInRoom(code) && !_roomManager.TryResolveSeatFromToken(code, token, out _))
        {
            return Unauthorized(new ServerErrorDto("Unauthorized", "Valid X-Session-Token header is required to save this room."));
        }

        try
        {
            SaveGameResponseDto saved = _roomManager.SaveRoom(code);
            return Ok(saved);
        }
        catch (GameException ex)
        {
            return BadRequest(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }

    [HttpPost("{code}/load")]
    public async Task<ActionResult<RoomSessionResponseDto>> LoadRoom(
        string code,
        [FromQuery] string? playerId,
        [FromBody] LoadGameRequestDto? request,
        CancellationToken cancellationToken)
    {
        string? resolvedPlayerId = playerId;
        string? token = GetSessionToken();
        if (!string.IsNullOrWhiteSpace(resolvedPlayerId))
        {
            if (!IsSeatAuthorized(code, resolvedPlayerId))
            {
                return Unauthorized(new ServerErrorDto("Unauthorized", "Valid X-Session-Token header is required."));
            }
        }
        else if (_roomManager.TryResolveSeatFromToken(code, token, out string? tokenPlayerId))
        {
            resolvedPlayerId = tokenPlayerId;
        }
        else if (_roomManager.HasHumanSessionInRoom(code))
        {
            return Unauthorized(new ServerErrorDto("Unauthorized", "Valid X-Session-Token header is required to load this room."));
        }

        try
        {
            RoomSessionResponseDto session = await _roomManager.LoadRoomAsync(
                code,
                request?.SaveId,
                resolvedPlayerId,
                cancellationToken);
            return Ok(session);
        }
        catch (SaveCorruptedException ex)
        {
            return UnprocessableEntity(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
        catch (GameException ex)
        {
            return BadRequest(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }

    [HttpGet("/api/configs")]
    public ActionResult<IReadOnlyList<RuleVariantDto>> ListRuleVariants() =>
        Ok(_roomManager.ListRuleVariants());

    [HttpGet("/api/saves")]
    public ActionResult<IReadOnlyList<SavedGameSummaryDto>> ListSavedGames([FromQuery] int limit = 20) =>
        Ok(_roomManager.ListSavedGames(limit));

    [HttpPost("/api/saves/{gameId}/resume")]
    public ActionResult<RoomSessionResponseDto> ResumeSavedGame(string gameId)
    {
        try
        {
            RoomSessionResponseDto session = _roomManager.ResumeSavedGame(gameId);
            return Ok(session);
        }
        catch (SaveCorruptedException ex)
        {
            return UnprocessableEntity(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
        catch (GameException ex)
        {
            return BadRequest(new ServerErrorDto(ex.ErrorCode.ToString(), ex.Message));
        }
    }
}
