using System.Collections.Concurrent;
using System.Security.Cryptography;
using LangNghe.AI;
using LangNghe.AI.Personalities;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;
using LangNghe.Infrastructure.Persistence;
using LangNghe.Server.Dtos;

namespace LangNghe.Server.Application;

public sealed record PendingPhaseTimeout(
    string RoomCode,
    string TargetPlayerId,
    TurnPhase ExpectedPhase);

public sealed record PendingBotTurn(
    string RoomCode,
    string BotPlayerId);

public sealed record ActionDispatchResult(
    bool Succeeded,
    IReadOnlyList<GameEvent> RawEvents,
    IReadOnlyDictionary<string, PlayerViewDto> ViewsByPlayer,
    IReadOnlyDictionary<string, IReadOnlyList<GameEventDto>> FilteredEventsByPlayer,
    ErrorCode? ErrorCode = null,
    string? ErrorMessage = null);

/// <summary>
/// Thread-safe room and match coordinator (GDD Section 16.5):
/// manages room lifecycle, seat authorization, GameEngine execution, EventFilter broadcasting,
/// Bot AI dispatch via PlayerView only, and SQLite Save/Load/Replay persistence.
/// </summary>
public sealed class RoomManager
{
    private static readonly string[] SeatColors =
    [
        "#B8332A",
        "#2B5B84",
        "#2F6E49",
        "#B97A1B"
    ];

    private static readonly IReadOnlyDictionary<ClanId, string> BotDisplayNames =
        new Dictionary<ClanId, string>
        {
            [ClanId.LyTruong] = "Bác Tư (Bot)",
            [ClanId.ThuongLai] = "Cô Ba (Bot)",
            [ClanId.ThoCa] = "Chú Năm (Bot)",
            [ClanId.ChaiLuoi] = "Cậu Sáu (Bot)",
            [ClanId.TamTang] = "Dì Bảy (Bot)"
        };

    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _quickMatchLock = new();
    private readonly GameConfig _baseConfig;
    private readonly IReadOnlyDictionary<string, GameConfig> _configVariants;
    private readonly GameEngine _engine;
    private readonly GameSetup _setup;
    private readonly HuongUocFactory _huongUocFactory;
    private readonly BotFactory _botFactory;
    private readonly ViewBuilder _viewBuilder;
    private readonly EventFilter _eventFilter;
    private readonly IGameRepository _repository;
    private readonly GameSaveSerializer _serializer;
    private readonly AuthService _authService;
    private readonly IGameBroadcaster _broadcaster;

    public RoomManager(
        GameConfig baseConfig,
        GameEngine engine,
        GameSetup setup,
        HuongUocFactory huongUocFactory,
        BotFactory botFactory,
        ViewBuilder viewBuilder,
        EventFilter eventFilter,
        IGameRepository repository,
        GameSaveSerializer serializer,
        AuthService authService,
        IGameBroadcaster? broadcaster = null,
        IReadOnlyDictionary<string, GameConfig>? configVariants = null)
    {
        _baseConfig = baseConfig ?? throw new ArgumentNullException(nameof(baseConfig));
        var variants = new Dictionary<string, GameConfig>(StringComparer.OrdinalIgnoreCase);
        if (configVariants is not null)
        {
            foreach ((string key, GameConfig cfg) in configVariants)
            {
                if (!string.IsNullOrWhiteSpace(key) && cfg is not null)
                {
                    variants[key.Trim()] = cfg;
                }
            }
        }

        if (!variants.ContainsKey("default"))
        {
            variants["default"] = _baseConfig;
        }

        _configVariants = variants;
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _setup = setup ?? throw new ArgumentNullException(nameof(setup));
        _huongUocFactory = huongUocFactory ?? throw new ArgumentNullException(nameof(huongUocFactory));
        _botFactory = botFactory ?? throw new ArgumentNullException(nameof(botFactory));
        _viewBuilder = viewBuilder ?? throw new ArgumentNullException(nameof(viewBuilder));
        _eventFilter = eventFilter ?? throw new ArgumentNullException(nameof(eventFilter));
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _authService = authService ?? throw new ArgumentNullException(nameof(authService));
        _broadcaster = broadcaster ?? NullGameBroadcaster.Instance;
    }

    public IReadOnlyList<RuleVariantDto> ListRuleVariants()
    {
        return _configVariants
            .OrderBy(kv => kv.Key.Equals("default", StringComparison.OrdinalIgnoreCase) ? 0
                : kv.Key.Equals("fast", StringComparison.OrdinalIgnoreCase) ? 1 : 2)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv => new RuleVariantDto(
                Key: kv.Key,
                Name: kv.Value.ConfigName,
                Version: kv.Value.ConfigVersion,
                VictoryPointsToWin: kv.Value.VictoryPointsToWin,
                TradeSeconds: kv.Value.Timers.TradeSeconds,
                BuildSeconds: kv.Value.Timers.BuildSeconds,
                DiscardSeconds: kv.Value.Timers.DiscardSeconds))
            .ToArray();
    }

    public bool SeatExists(string roomCode, string playerId)
    {
        if (string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(playerId) ||
            !_rooms.TryGetValue(roomCode.Trim(), out GameRoom? room))
        {
            return false;
        }

        lock (room.SyncRoot)
        {
            return room.Seats.Any(s => string.Equals(s.PlayerId, playerId, StringComparison.Ordinal)) ||
                   (room.State?.Players.Any(p => string.Equals(p.Id, playerId, StringComparison.Ordinal)) ?? false);
        }
    }

    public bool IsTokenRequiredForSeat(string roomCode, string playerId) =>
        _authService.HasSeat(roomCode, playerId);

    public bool ValidateSeatSession(string roomCode, string playerId, string? token) =>
        _authService.IsTokenValidForSeat(token, roomCode, playerId);

    public bool HasHumanSessionInRoom(string roomCode) =>
        _authService.HasAnySeatInRoom(roomCode);

    public bool TryResolveSeatFromToken(string roomCode, string? token, out string? playerId)
    {
        playerId = null;
        if (_authService.TryValidateForRoom(token, roomCode, out PlayerSessionToken? session) && session is not null)
        {
            playerId = session.PlayerId;
            return true;
        }

        return false;
    }

    public int EvictStaleFinishedRooms(DateTimeOffset nowUtc, TimeSpan? finishedTtl = null) =>
        EvictStaleRooms(nowUtc, finishedTtl);

    public int EvictStaleRooms(DateTimeOffset nowUtc, TimeSpan? finishedTtl = null)
    {
        TimeSpan ttl = finishedTtl ?? TimeSpan.FromMinutes(5);
        int evicted = 0;

        foreach ((string code, GameRoom room) in _rooms.ToArray())
        {
            bool shouldRemove = false;
            lock (room.SyncRoot)
            {
                bool hasHumans = room.Seats.Any(s => !s.IsBot);
                if (room.IsClosed || (room.State is null && !hasHumans))
                {
                    room.IsClosed = true;
                    shouldRemove = true;
                }
                else if (room.State?.TurnState.Phase == TurnPhase.Finished &&
                         room.FinishedAtUtc.HasValue &&
                         nowUtc - room.FinishedAtUtc.Value >= ttl)
                {
                    room.IsClosed = true;
                    shouldRemove = true;
                }
            }

            if (shouldRemove && _rooms.TryRemove(code, out _))
            {
                _authService.RevokeRoom(code);
                evicted++;
            }
        }

        return evicted;
    }

    public IReadOnlyList<RoomListingDto> ListRooms()
    {
        EvictStaleRooms(DateTimeOffset.UtcNow);
        var list = new List<RoomListingDto>();
        foreach (GameRoom room in _rooms.Values)
        {
            lock (room.SyncRoot)
            {
                // Return ONLY genuinely open public Waiting rooms with >= 1 human player.
                // Never expose Finished, InGame, Private, PvE (AutoStart), or Resumed-save rooms.
                if (room.IsClosed ||
                    room.IsPrivate ||
                    room.Status != "Waiting" ||
                    !room.Seats.Any(s => !s.IsBot))
                {
                    continue;
                }

                string mode = room.Seats.Any(s => s.IsBot)
                    ? "DienCho"
                    : "TrucTuyen";

                list.Add(new RoomListingDto(
                    Code: room.Code,
                    Name: room.Name,
                    Host: room.HostName,
                    Mode: mode,
                    PlayersCount: room.Seats.Count,
                    MaxPlayers: room.MaxPlayers,
                    Timers: new TimerSettingsDto(
                        room.Config.Timers.TradeSeconds,
                        room.Config.Timers.BuildSeconds,
                        room.Config.Timers.DiscardSeconds),
                    HasBots: room.Seats.Any(s => s.IsBot),
                    Status: room.Status,
                    IsPrivate: room.IsPrivate,
                    IsQuickMatch: room.IsQuickMatch));
            }
        }

        return list
            .OrderByDescending(r => r.IsQuickMatch)
            .ThenBy(r => r.Code, StringComparer.Ordinal)
            .ToList();
    }

    public RoomSessionResponseDto QuickMatch(QuickMatchRequestDto request)
    {
        ArgumentNullException.ThrowIfNull(request);

        GameConfig? requestedConfig = string.IsNullOrWhiteSpace(request.ConfigVariant)
            ? null
            : ResolveRuleVariant(request.ConfigVariant);
        GameConfig effectiveConfig = requestedConfig ?? _baseConfig;
        int clampedMaxPlayers = Math.Clamp(request.MaxPlayers, effectiveConfig.MinPlayers, effectiveConfig.MaxPlayers);

        lock (_quickMatchLock)
        {
            EvictStaleRooms(DateTimeOffset.UtcNow);

            for (int attempt = 0; attempt < 3; attempt++)
            {
                GameRoom? bestCandidate = null;
                int bestPriority = -1;
                int bestSeats = -1;
                DateTimeOffset bestCreated = DateTimeOffset.MaxValue;

                foreach (GameRoom room in _rooms.Values)
                {
                    lock (room.SyncRoot)
                    {
                        if (room.IsClosed ||
                            room.IsPrivate ||
                            room.Status != "Waiting" ||
                            !room.Seats.Any(s => !s.IsBot) ||
                            room.Seats.Count >= room.MaxPlayers)
                        {
                            continue;
                        }

                        if (requestedConfig is not null &&
                            !string.Equals(room.Config.ConfigName, requestedConfig.ConfigName, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        int priority = (room.IsQuickMatch ? 2 : 0) + (room.MaxPlayers == clampedMaxPlayers ? 1 : 0);
                        bool isBetter = bestCandidate is null
                            || priority > bestPriority
                            || (priority == bestPriority && room.Seats.Count > bestSeats)
                            || (priority == bestPriority && room.Seats.Count == bestSeats && room.CreatedAtUtc < bestCreated);

                        if (isBetter)
                        {
                            bestCandidate = room;
                            bestPriority = priority;
                            bestSeats = room.Seats.Count;
                            bestCreated = room.CreatedAtUtc;
                        }
                    }
                }

                if (bestCandidate is null)
                {
                    break;
                }

                if (TryJoinWaitingRoom(bestCandidate, new JoinRoomRequestDto(request.PlayerName, request.ClanId), out RoomSessionResponseDto? joined) &&
                    joined is not null)
                {
                    return joined;
                }
            }

            string hostName = string.IsNullOrWhiteSpace(request.PlayerName) ? "Trưởng tộc" : request.PlayerName.Trim();
            return CreateRoom(new CreateRoomRequestDto(
                RoomName: $"Ghép nhanh · {hostName}",
                PlayerName: hostName,
                ClanId: request.ClanId,
                MaxPlayers: clampedMaxPlayers,
                BotCount: 0,
                AutoStart: false,
                ConfigVariant: string.IsNullOrWhiteSpace(request.ConfigVariant) ? "default" : request.ConfigVariant,
                IsPrivate: false,
                IsQuickMatch: true));
        }
    }

    public RoomSessionResponseDto CreateRoom(CreateRoomRequestDto request)
    {
        ArgumentNullException.ThrowIfNull(request);

        GameConfig selectedBaseConfig = ResolveRuleVariant(request.ConfigVariant);
        int maxPlayers = Math.Clamp(request.MaxPlayers, selectedBaseConfig.MinPlayers, selectedBaseConfig.MaxPlayers);
        TimerSettingsDto timers = request.Timers ?? new TimerSettingsDto(
            selectedBaseConfig.Timers.TradeSeconds,
            selectedBaseConfig.Timers.BuildSeconds,
            selectedBaseConfig.Timers.DiscardSeconds);

        GameConfig roomConfig = selectedBaseConfig with
        {
            ChoPhienIntervalRounds = request.ChoPhienIntervalRounds is int interval
                ? Math.Clamp(interval, 2, 6)
                : selectedBaseConfig.ChoPhienIntervalRounds,
            Timers = new TimerConfig(
                TradeSeconds: Math.Clamp(timers.Trade, 5, 600),
                BuildSeconds: Math.Clamp(timers.Build, 5, 600),
                DiscardSeconds: Math.Clamp(timers.Discard, 5, 300))
        };

        string code = GenerateRoomCode();
        string hostName = string.IsNullOrWhiteSpace(request.PlayerName) ? "Trưởng tộc" : request.PlayerName.Trim();
        string roomName = string.IsNullOrWhiteSpace(request.RoomName) ? $"Bàn của {hostName}" : request.RoomName.Trim();

        IReadOnlyList<HoiLangType>? pinnedHoiLangs = request.PinnedHoiLangs is { Count: > 0 }
            ? request.PinnedHoiLangs.Distinct().Take(roomConfig.HoiLangCountPerGame).ToArray()
            : null;

        bool effectiveIsPrivate = request.IsPrivate || request.AutoStart;
        bool effectiveIsQuickMatch = !effectiveIsPrivate && request.IsQuickMatch;

        var room = new GameRoom(
            code,
            roomName,
            hostName,
            maxPlayers,
            roomConfig,
            request.AllowBotTakeover,
            pinnedHoiLangs,
            isPrivate: effectiveIsPrivate,
            isQuickMatch: effectiveIsQuickMatch);

        string hostPlayerId = room.AllocateSeatPlayerId();
        room.HostPlayerId = hostPlayerId;
        room.Seats.Add(new RoomSeat(
            PlayerId: hostPlayerId,
            Name: hostName,
            Color: SeatColors[0],
            ClanId: request.ClanId,
            IsBot: false,
            BotDifficultyDisplay: null,
            BotStrategyKey: null));

        var usedClans = new HashSet<ClanId> { request.ClanId };
        IReadOnlyList<BotSlotConfigDto> botSlots = effectiveIsQuickMatch
            ? []
            : BuildBotSlots(request, maxPlayers - 1, usedClans);

        for (int i = 0; i < botSlots.Count && room.Seats.Count < maxPlayers; i++)
        {
            BotSlotConfigDto slot = botSlots[i];
            int seatIdx = room.Seats.Count;
            string pid = room.AllocateSeatPlayerId();
            string displayDiff = NormalizeDifficultyDisplay(slot.Difficulty);
            string strategyKey = MapDifficultyToFactoryKey(slot.Difficulty);
            string botName = BotDisplayNames.GetValueOrDefault(slot.ClanId, $"Bot {seatIdx + 1}");

            room.Seats.Add(new RoomSeat(
                PlayerId: pid,
                Name: botName,
                Color: SeatColors[seatIdx % SeatColors.Length],
                ClanId: slot.ClanId,
                IsBot: true,
                BotDifficultyDisplay: displayDiff,
                BotStrategyKey: strategyKey));
        }

        _rooms[code] = room;
        PlayerSessionToken token = _authService.IssueToken(code, hostPlayerId, hostName);

        PlayerViewDto? view = null;
        string status = "Waiting";

        if (request.AutoStart && room.Seats.Count >= roomConfig.MinPlayers)
        {
            RoomSessionResponseDto started = StartGame(code, hostPlayerId);
            view = started.View;
            status = started.Status;
        }

        RoomLobbyDto lobby;
        lock (room.SyncRoot)
        {
            lobby = BuildRoomLobbyDtoLocked(room);
        }

        return new RoomSessionResponseDto(
            RoomCode: code,
            PlayerId: hostPlayerId,
            Token: token.Token,
            Status: status,
            View: view,
            Lobby: lobby);
    }

    public RoomSessionResponseDto JoinRoom(string roomCode, JoinRoomRequestDto request)
    {
        ArgumentNullException.ThrowIfNull(request);
        GameRoom room = GetRoomOrThrow(roomCode);

        lock (room.SyncRoot)
        {
            if (room.IsClosed)
            {
                throw new InvalidMoveException(ErrorCode.InvalidAction, $"Room '{room.Code}' was not found.");
            }

            if (room.State is not null)
            {
                throw new InvalidMoveException(ErrorCode.InvalidAction, $"Phòng {room.Code} đã bắt đầu.");
            }

            if (room.Seats.Count >= room.MaxPlayers)
            {
                throw new InvalidMoveException(ErrorCode.InvalidAction, $"Phòng {room.Code} đã đủ {room.MaxPlayers} người chơi.");
            }

            return AddHumanSeatLocked(room, request);
        }
    }

    private bool TryJoinWaitingRoom(GameRoom room, JoinRoomRequestDto request, out RoomSessionResponseDto? session)
    {
        session = null;
        lock (room.SyncRoot)
        {
            if (room.IsClosed || room.State is not null || room.Seats.Count >= room.MaxPlayers || !room.Seats.Any(s => !s.IsBot))
            {
                return false;
            }

            session = AddHumanSeatLocked(room, request);
            return true;
        }
    }

    private RoomSessionResponseDto AddHumanSeatLocked(GameRoom room, JoinRoomRequestDto request)
    {
        int seatIdx = room.Seats.Count;
        string playerId = room.AllocateSeatPlayerId();
        string name = string.IsNullOrWhiteSpace(request.PlayerName) ? $"Người chơi {seatIdx + 1}" : request.PlayerName.Trim();

        ClanId chosenClan = request.ClanId;
        if (room.Seats.Any(s => s.ClanId == chosenClan))
        {
            var usedClans = room.Seats.Select(s => s.ClanId).ToHashSet();
            chosenClan = PickNextUnusedClan(usedClans);
        }

        string color = PickNextUnusedColor(room.Seats);
        room.Seats.Add(new RoomSeat(
            PlayerId: playerId,
            Name: name,
            Color: color,
            ClanId: chosenClan,
            IsBot: false,
            BotDifficultyDisplay: null,
            BotStrategyKey: null));

        PlayerSessionToken token = _authService.IssueToken(room.Code, playerId, name);
        return new RoomSessionResponseDto(
            RoomCode: room.Code,
            PlayerId: playerId,
            Token: token.Token,
            Status: "Waiting",
            View: null,
            Lobby: BuildRoomLobbyDtoLocked(room));
    }

    public RoomLobbyDto GetRoomLobby(string roomCode)
    {
        GameRoom room = GetRoomOrThrow(roomCode);
        lock (room.SyncRoot)
        {
            return BuildRoomLobbyDtoLocked(room);
        }
    }

    public bool TryGetRoomLobby(string roomCode, out RoomLobbyDto? lobby)
    {
        lobby = null;
        if (string.IsNullOrWhiteSpace(roomCode) || !_rooms.TryGetValue(roomCode.Trim(), out GameRoom? room))
        {
            return false;
        }

        lock (room.SyncRoot)
        {
            lobby = BuildRoomLobbyDtoLocked(room);
            return true;
        }
    }

    public RoomLobbyDto AddBotToRoom(string roomCode, string requestingPlayerId, AddBotToRoomRequestDto? request = null)
    {
        GameRoom room = GetRoomOrThrow(roomCode);
        lock (room.SyncRoot)
        {
            if (room.State is not null)
            {
                throw new InvalidMoveException(ErrorCode.InvalidPhase, $"Phòng {room.Code} đã bắt đầu, không thể thêm Bot.");
            }

            if (!string.Equals(room.HostPlayerId, requestingPlayerId, StringComparison.Ordinal))
            {
                throw new InvalidMoveException(ErrorCode.NotYourTurn, "Chỉ chủ phòng mới được thêm Bot vào bàn.");
            }

            if (room.Seats.Count >= room.MaxPlayers)
            {
                throw new InvalidMoveException(ErrorCode.InvalidAction, $"Phòng {room.Code} đã đủ {room.MaxPlayers} ghế.");
            }

            var usedClans = room.Seats.Select(s => s.ClanId).ToHashSet();
            ClanId chosenClan = request?.ClanId is ClanId preferred && usedClans.Add(preferred)
                ? preferred
                : PickNextUnusedClan(usedClans);

            string diffRaw = request?.Difficulty ?? "Thuong";
            string displayDiff = NormalizeDifficultyDisplay(diffRaw);
            string strategyKey = MapDifficultyToFactoryKey(diffRaw);
            string pid = room.AllocateSeatPlayerId();
            string botName = BotDisplayNames.GetValueOrDefault(chosenClan, $"Bot {room.Seats.Count + 1}");

            room.Seats.Add(new RoomSeat(
                PlayerId: pid,
                Name: botName,
                Color: PickNextUnusedColor(room.Seats),
                ClanId: chosenClan,
                IsBot: true,
                BotDifficultyDisplay: displayDiff,
                BotStrategyKey: strategyKey));

            return BuildRoomLobbyDtoLocked(room);
        }
    }

    public RoomLobbyDto? RemoveSeatFromRoom(string roomCode, string requestingPlayerId, string targetPlayerId)
    {
        GameRoom room = GetRoomOrThrow(roomCode);

        lock (room.SyncRoot)
        {
            if (room.IsClosed)
            {
                throw new InvalidMoveException(ErrorCode.InvalidAction, $"Room '{room.Code}' was not found.");
            }

            if (room.State is not null)
            {
                throw new InvalidMoveException(ErrorCode.InvalidPhase, $"Phòng {room.Code} đã bắt đầu.");
            }

            bool isHost = string.Equals(room.HostPlayerId, requestingPlayerId, StringComparison.Ordinal);
            bool isSelf = string.Equals(requestingPlayerId, targetPlayerId, StringComparison.Ordinal);
            if (!isHost && !isSelf)
            {
                throw new InvalidMoveException(ErrorCode.NotYourTurn, "Chỉ chủ phòng mới có thể gỡ người khác khỏi bàn chờ.");
            }

            int removed = room.Seats.RemoveAll(s => string.Equals(s.PlayerId, targetPlayerId, StringComparison.Ordinal));
            if (removed == 0)
            {
                throw new InvalidMoveException(ErrorCode.InvalidAction, $"Không tìm thấy ghế '{targetPlayerId}'.");
            }

            _authService.RevokeSeat(room.Code, targetPlayerId);

            RoomSeat? nextHuman = room.Seats.FirstOrDefault(s => !s.IsBot);
            if (nextHuman is null)
            {
                room.IsClosed = true;
                room.Seats.Clear();
                _rooms.TryRemove(room.Code, out _);
                _authService.RevokeRoom(room.Code);
                return null;
            }

            if (string.Equals(targetPlayerId, room.HostPlayerId, StringComparison.Ordinal))
            {
                room.HostPlayerId = nextHuman.PlayerId;
                room.HostName = nextHuman.Name;
            }

            return BuildRoomLobbyDtoLocked(room);
        }
    }

    public async Task BroadcastRoomLobbyAsync(string roomCode, CancellationToken cancellationToken = default)
    {
        if (TryGetRoomLobby(roomCode, out RoomLobbyDto? lobby) && lobby is not null)
        {
            await _broadcaster.SendRoomLobbyUpdatedAsync(roomCode.Trim().ToUpperInvariant(), lobby, cancellationToken);
        }
    }

    public async Task BroadcastAllPlayerViewsAsync(string roomCode, CancellationToken cancellationToken = default)
    {
        if (!_rooms.TryGetValue(roomCode.Trim(), out GameRoom? room))
        {
            return;
        }

        Dictionary<string, PlayerViewDto> views;
        RoomLobbyDto lobby;
        lock (room.SyncRoot)
        {
            if (room.State is null)
            {
                return;
            }

            lobby = BuildRoomLobbyDtoLocked(room);
            views = BuildAllPlayerViewsLocked(room, DateTimeOffset.UtcNow);
        }

        await _broadcaster.SendRoomLobbyUpdatedAsync(room.Code, lobby, cancellationToken);
        foreach ((string pid, PlayerViewDto view) in views)
        {
            await _broadcaster.SendPlayerViewAsync(room.Code, pid, view, cancellationToken);
        }
    }

    public RoomSessionResponseDto StartGame(
        string roomCode,
        string? requestingPlayerId = null,
        int? fixedSeed = null,
        bool fillWithBots = false)
    {
        GameRoom room = GetRoomOrThrow(roomCode);

        lock (room.SyncRoot)
        {
            if (room.State is null)
            {
                if (!string.IsNullOrWhiteSpace(requestingPlayerId) &&
                    !string.Equals(room.HostPlayerId, requestingPlayerId, StringComparison.Ordinal))
                {
                    throw new InvalidMoveException(ErrorCode.NotYourTurn, "Chỉ chủ phòng mới có quyền bắt đầu ván đấu.");
                }

                if (room.Seats.Count < room.Config.MinPlayers)
                {
                    if (!fillWithBots)
                    {
                        throw new InvalidMoveException(
                            ErrorCode.InvalidAction,
                            $"Cần tối thiểu {room.Config.MinPlayers} người chơi để bắt đầu (hiện có {room.Seats.Count}/{room.MaxPlayers}). Hãy chờ thêm người thật hoặc bấm Thêm Bot.");
                    }

                    var usedClans = room.Seats.Select(s => s.ClanId).ToHashSet();
                    while (room.Seats.Count < room.Config.MinPlayers)
                    {
                        ClanId clan = PickNextUnusedClan(usedClans);
                        int idx = room.Seats.Count;
                        room.Seats.Add(new RoomSeat(
                            PlayerId: room.AllocateSeatPlayerId(),
                            Name: BotDisplayNames.GetValueOrDefault(clan, $"Bot {idx + 1}"),
                            Color: PickNextUnusedColor(room.Seats),
                            ClanId: clan,
                            IsBot: true,
                            BotDifficultyDisplay: "Thuong",
                            BotStrategyKey: "Normal"));
                    }
                }

                int seed = fixedSeed ?? RandomNumberGenerator.GetInt32(1, int.MaxValue);
                string gameId = $"{room.Code}-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
                var setupInfos = room.Seats
                    .Select(s => new PlayerSetupInfo(s.PlayerId, s.Name, s.ClanId, s.Color, s.IsBot))
                    .ToList();

                room.State = _setup.CreateNewGame(gameId, seed, room.Config, setupInfos, pinnedHoiLangs: room.PinnedHoiLangs);
                room.GameId = gameId;
                room.StartedAtUtc = DateTimeOffset.UtcNow;
                room.ActionLog.Clear();
                room.EventLog.Clear();
                room.PublicLogs.Clear();
                room.BotsByPlayerId.Clear();
                room.BotRngsByPlayerId.Clear();

                RebuildBotsLocked(room, seed);
                ResetPhaseTimerLocked(room, DateTimeOffset.UtcNow);
                room.LastBotActionAtUtc = DateTimeOffset.UtcNow;

                GameEvent startEvent = room.State.CreateEvent(
                    EventCode.GameStarted,
                    EventVisibility.Public,
                    actorPlayerId: null,
                    publicPayload: new Dictionary<string, string>
                    {
                        ["roomCode"] = room.Code,
                        ["seed"] = seed.ToString()
                    });
                room.EventLog.Add(startEvent);
                GameEventDto startDto = GameEventMapper.ToDto(startEvent, room.State, DateTimeOffset.UtcNow);
                room.PublicLogs.Add(GameEventMapper.ToLogEntry(startDto));
            }

            string viewerId = !string.IsNullOrWhiteSpace(requestingPlayerId) &&
                              room.State.Players.Any(p => p.Id == requestingPlayerId)
                ? requestingPlayerId
                : room.State.Players[0].Id;

            PlayerViewDto view = BuildPlayerViewDtoLocked(room, viewerId, DateTimeOffset.UtcNow);
            string status = room.State.TurnState.Phase == TurnPhase.Finished ? "Finished" : "InGame";

            return new RoomSessionResponseDto(
                RoomCode: room.Code,
                PlayerId: viewerId,
                Token: string.Empty,
                Status: status,
                View: view,
                Lobby: BuildRoomLobbyDtoLocked(room));
        }
    }

    public PlayerViewDto GetPlayerView(string roomCode, string playerId)
    {
        GameRoom room = GetRoomOrThrow(roomCode);
        lock (room.SyncRoot)
        {
            if (room.State is null)
            {
                throw new InvalidMoveException(ErrorCode.InvalidPhase, $"Room {room.Code} has not started yet.");
            }

            return BuildPlayerViewDtoLocked(room, playerId, DateTimeOffset.UtcNow);
        }
    }

    public bool TryGetPlayerView(string roomCode, string playerId, out PlayerViewDto? view)
    {
        view = null;
        if (string.IsNullOrWhiteSpace(roomCode) || !_rooms.TryGetValue(roomCode.Trim(), out GameRoom? room))
        {
            return false;
        }

        lock (room.SyncRoot)
        {
            if (room.State is null || room.State.Players.All(p => p.Id != playerId))
            {
                return false;
            }

            view = BuildPlayerViewDtoLocked(room, playerId, DateTimeOffset.UtcNow);
            return true;
        }
    }

    public async Task<ActionDispatchResult> SubmitClientActionAsync(
        string roomCode,
        string playerId,
        ClientGameActionDto dto,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        GameRoom room = GetRoomOrThrow(roomCode);

        ActionDispatchResult result;
        lock (room.SyncRoot)
        {
            if (room.State is null)
            {
                throw new InvalidMoveException(ErrorCode.InvalidPhase, $"Room {room.Code} has not started yet.");
            }

            Player player = room.State.GetPlayer(playerId);

            if (dto.IsChatAction)
            {
                result = HandleChatLocked(room, player, dto.ExtractChatMessage() ?? string.Empty);
            }
            else
            {
                GameAction domainAction = dto.ToDomainAction(playerId, room.State);
                ValidatePlayerTurnAuthority(room.State, playerId, domainAction);
                result = ApplyDomainActionLocked(room, domainAction, DateTimeOffset.UtcNow);
            }
        }

        await BroadcastDispatchResultAsync(room.Code, result, cancellationToken);
        return result;
    }

    public async Task<ActionDispatchResult> SubmitSystemActionAsync(
        string roomCode,
        GameAction action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        GameRoom room = GetRoomOrThrow(roomCode);

        ActionDispatchResult result;
        lock (room.SyncRoot)
        {
            if (room.State is null || room.State.TurnState.Phase == TurnPhase.Finished)
            {
                return new ActionDispatchResult(
                    Succeeded: false,
                    RawEvents: [],
                    ViewsByPlayer: new Dictionary<string, PlayerViewDto>(),
                    FilteredEventsByPlayer: new Dictionary<string, IReadOnlyList<GameEventDto>>(),
                    ErrorCode: ErrorCode.GameAlreadyFinished,
                    ErrorMessage: "Room is not active.");
            }

            result = ApplyDomainActionLocked(room, action, DateTimeOffset.UtcNow);
        }

        await BroadcastDispatchResultAsync(room.Code, result, cancellationToken);
        return result;
    }

    public async Task SetBotSpeedAsync(string roomCode, int speed, CancellationToken cancellationToken = default)
    {
        GameRoom room = GetRoomOrThrow(roomCode);
        Dictionary<string, PlayerViewDto> views;

        lock (room.SyncRoot)
        {
            room.BotSpeed = speed switch
            {
                >= 4 => 4,
                >= 2 => 2,
                _ => 1
            };

            if (room.State is null)
            {
                return;
            }

            views = BuildAllPlayerViewsLocked(room, DateTimeOffset.UtcNow);
        }

        foreach ((string pid, PlayerViewDto view) in views)
        {
            await _broadcaster.SendPlayerViewAsync(room.Code, pid, view, cancellationToken);
        }
    }

    public SaveGameResponseDto SaveRoom(string roomCode)
    {
        GameRoom room = GetRoomOrThrow(roomCode);
        lock (room.SyncRoot)
        {
            if (room.State is null)
            {
                throw new InvalidMoveException(ErrorCode.InvalidPhase, $"Room {room.Code} has not started yet.");
            }

            GameRecord record = BuildGameRecordLocked(room);
            _repository.SaveGame(record);

            return new SaveGameResponseDto(
                SaveId: record.GameId,
                RoomCode: room.Code,
                SavedAt: DateTimeOffset.UtcNow.ToString("O"));
        }
    }

    public async Task<RoomSessionResponseDto> LoadRoomAsync(
        string roomCode,
        string? saveId = null,
        string? requestingPlayerId = null,
        CancellationToken cancellationToken = default)
    {
        GameRoom room = GetRoomOrThrow(roomCode);
        Dictionary<string, PlayerViewDto> views;
        RoomLobbyDto lobby;
        string status;

        lock (room.SyncRoot)
        {
            string lookupId = !string.IsNullOrWhiteSpace(saveId) ? saveId.Trim() : room.GameId;
            if (string.IsNullOrWhiteSpace(lookupId))
            {
                throw new SaveCorruptedException($"No saved game ID found for room {room.Code}.");
            }

            GameRecord? record = _repository.LoadGame(lookupId);
            if (record is null)
            {
                throw new SaveCorruptedException($"Saved game '{lookupId}' was not found in repository.");
            }

            GameState restored = _serializer.DeserializeGameState(record.SnapshotJson, _huongUocFactory);

            // Preserve any existing bot difficulty metadata while syncing seats cleanly from restored state
            var priorSeats = room.Seats.ToDictionary(s => s.PlayerId, StringComparer.Ordinal);
            room.Seats.Clear();
            foreach (Player p in restored.Players)
            {
                priorSeats.TryGetValue(p.Id, out RoomSeat? existing);
                room.Seats.Add(new RoomSeat(
                    PlayerId: p.Id,
                    Name: p.Name,
                    Color: p.Color,
                    ClanId: p.Clan.Id,
                    IsBot: p.IsBot,
                    BotDifficultyDisplay: p.IsBot ? (existing?.BotDifficultyDisplay ?? "Thuong") : null,
                    BotStrategyKey: p.IsBot ? (existing?.BotStrategyKey ?? "Normal") : null));
            }

            RoomSeat hostSeat = room.Seats.FirstOrDefault(s => !s.IsBot) ?? room.Seats[0];
            room.HostPlayerId = hostSeat.PlayerId;
            room.HostName = hostSeat.Name;

            room.State = restored;
            room.GameId = record.GameId;
            room.FinishedRecordPersisted = restored.TurnState.Phase == TurnPhase.Finished;
            room.FinishedAtUtc = room.FinishedRecordPersisted ? DateTimeOffset.UtcNow : null;
            room.PendingHumanOfferId = null;
            room.ActionLog.Clear();
            room.ActionLog.AddRange(record.ActionLog);
            room.EventLog.Clear();
            room.EventLog.AddRange(record.EventLog);
            room.PublicLogs.Clear();

            foreach (GameEvent ev in record.EventLog.TakeLast(80))
            {
                GameEvent? pubEv = _eventFilter.FilterForPlayer(ev, "__public__");
                if (pubEv is not null)
                {
                    GameEventDto dto = GameEventMapper.ToDto(pubEv, restored, record.CreatedAtUtc);
                    room.PublicLogs.Add(GameEventMapper.ToLogEntry(dto));
                }
            }

            RebuildBotsLocked(room, restored.Seed);
            ResetPhaseTimerLocked(room, DateTimeOffset.UtcNow);

            status = restored.TurnState.Phase == TurnPhase.Finished ? "Finished" : "InGame";
            lobby = BuildRoomLobbyDtoLocked(room);
            views = BuildAllPlayerViewsLocked(room, DateTimeOffset.UtcNow);
        }

        await _broadcaster.SendRoomLobbyUpdatedAsync(room.Code, lobby, cancellationToken);
        foreach ((string pid, PlayerViewDto view) in views)
        {
            await _broadcaster.SendPlayerViewAsync(room.Code, pid, view, cancellationToken);
        }

        string resolvedCallerId = !string.IsNullOrWhiteSpace(requestingPlayerId) ? requestingPlayerId.Trim() : string.Empty;
        PlayerViewDto? callerView = !string.IsNullOrWhiteSpace(resolvedCallerId)
            ? views.GetValueOrDefault(resolvedCallerId)
            : null;

        return new RoomSessionResponseDto(
            RoomCode: room.Code,
            PlayerId: resolvedCallerId,
            Token: string.Empty,
            Status: status,
            View: callerView,
            Lobby: lobby);
    }

    public IReadOnlyList<SavedGameSummaryDto> ListSavedGames(int limit = 20)
    {
        int clampedLimit = Math.Clamp(limit, 1, 100);
        IReadOnlyList<ReplaySummary> records = _repository.ListGames(clampedLimit);
        var results = new List<SavedGameSummaryDto>(records.Count);

        foreach (ReplaySummary summary in records)
        {
            string roomCode = summary.GameId.Contains('-')
                ? summary.GameId.Split('-')[0]
                : summary.GameId;

            string statusText = summary.IsFinished ? "Đã kết thúc" : "Đang chơi dở";
            string configLabel = summary.ConfigName.Equals("fast-game", StringComparison.OrdinalIgnoreCase)
                ? "Chơi nhanh (8đ)"
                : "Chuẩn (10đ)";
            string playersText = string.Join(
                ", ",
                summary.PlayersSummary.Select(p => $"{p.Name} ({p.FinalVp}đ)"));

            results.Add(new SavedGameSummaryDto(
                GameId: summary.GameId,
                RoomCode: roomCode,
                ConfigName: summary.ConfigName,
                PlayedAt: summary.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                IsFinished: summary.IsFinished,
                TurnCount: Math.Max(1, summary.ActionCount / 3),
                PlayerCount: summary.PlayersSummary.Count,
                SummaryLabel: $"{statusText} · {configLabel} · {playersText}"));
        }

        return results;
    }

    public RoomSessionResponseDto ResumeSavedGame(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            throw new SaveCorruptedException("Saved game ID cannot be empty.");
        }

        string lookupId = gameId.Trim();
        GameRecord? record = _repository.LoadGame(lookupId);
        if (record is null)
        {
            throw new SaveCorruptedException($"Saved game '{lookupId}' was not found in repository.");
        }

        GameState restored = _serializer.DeserializeGameState(record.SnapshotJson, _huongUocFactory);
        if (restored.Players.Count == 0)
        {
            throw new SaveCorruptedException($"Saved game '{lookupId}' contains no players.");
        }

        string code = GenerateRoomCode();
        Player primaryPlayer = restored.Players.FirstOrDefault(p => !p.IsBot) ?? restored.Players[0];
        string roomName = $"Tiếp tục · {record.GameId}";

        var room = new GameRoom(
            code: code,
            name: roomName,
            hostName: primaryPlayer.Name,
            maxPlayers: Math.Max(restored.Config.MinPlayers, restored.Players.Count),
            config: restored.Config,
            allowBotTakeover: true,
            isPrivate: true,
            isQuickMatch: false);

        lock (room.SyncRoot)
        {
            foreach (Player p in restored.Players)
            {
                room.Seats.Add(new RoomSeat(
                    PlayerId: p.Id,
                    Name: p.Name,
                    Color: p.Color,
                    ClanId: p.Clan.Id,
                    IsBot: p.IsBot,
                    BotDifficultyDisplay: p.IsBot ? "Thuong" : null,
                    BotStrategyKey: p.IsBot ? "Normal" : null));
            }

            room.SyncSeatSequence(restored.Players.Count);
            room.HostPlayerId = primaryPlayer.Id;
            room.HostName = primaryPlayer.Name;
            room.State = restored;
            room.GameId = record.GameId;
            room.StartedAtUtc = record.CreatedAtUtc;
            room.FinishedRecordPersisted = restored.TurnState.Phase == TurnPhase.Finished;
            room.FinishedAtUtc = room.FinishedRecordPersisted ? DateTimeOffset.UtcNow : null;
            room.PendingHumanOfferId = null;

            room.ActionLog.AddRange(record.ActionLog);
            room.EventLog.AddRange(record.EventLog);
            foreach (GameEvent ev in record.EventLog.TakeLast(80))
            {
                GameEvent? pubEv = _eventFilter.FilterForPlayer(ev, "__public__");
                if (pubEv is not null)
                {
                    GameEventDto dto = GameEventMapper.ToDto(pubEv, restored, record.CreatedAtUtc);
                    room.PublicLogs.Add(GameEventMapper.ToLogEntry(dto));
                }
            }

            RebuildBotsLocked(room, restored.Seed);
            ResetPhaseTimerLocked(room, DateTimeOffset.UtcNow);
            room.LastBotActionAtUtc = DateTimeOffset.UtcNow;

            _rooms[code] = room;
            PlayerSessionToken token = _authService.IssueToken(code, primaryPlayer.Id, primaryPlayer.Name);

            string status = restored.TurnState.Phase == TurnPhase.Finished ? "Finished" : "InGame";
            RoomLobbyDto lobby = BuildRoomLobbyDtoLocked(room);
            PlayerViewDto view = BuildPlayerViewDtoLocked(room, primaryPlayer.Id, DateTimeOffset.UtcNow);

            return new RoomSessionResponseDto(
                RoomCode: code,
                PlayerId: primaryPlayer.Id,
                Token: token.Token,
                Status: status,
                View: view,
                Lobby: lobby);
        }
    }

    private GameConfig ResolveRuleVariant(string? configVariant)
    {
        if (string.IsNullOrWhiteSpace(configVariant))
        {
            return _baseConfig;
        }

        string key = configVariant.Trim();
        if (_configVariants.TryGetValue(key, out GameConfig? cfg))
        {
            return cfg;
        }

        GameConfig? byName = _configVariants.Values.FirstOrDefault(c =>
            string.Equals(c.ConfigName, key, StringComparison.OrdinalIgnoreCase));
        if (byName is not null)
        {
            return byName;
        }

        throw new InvalidMoveException(ErrorCode.InvalidConfig, $"Unknown rule variant '{configVariant}'.");
    }

    public IReadOnlyList<PendingPhaseTimeout> GetExpiredPhaseTimeouts(DateTimeOffset nowUtc)
    {
        EvictStaleRooms(nowUtc);
        var expired = new List<PendingPhaseTimeout>();
        foreach (GameRoom room in _rooms.Values)
        {
            lock (room.SyncRoot)
            {
                if (room.State is null || room.State.TurnState.Phase == TurnPhase.Finished)
                {
                    continue;
                }

                if (nowUtc < room.PhaseDeadlineUtc)
                {
                    continue;
                }

                TurnPhase phase = room.State.TurnState.Phase;
                string targetPlayerId = phase is TurnPhase.RollFirstPlayer or TurnPhase.NuocLonDiscard or TurnPhase.ChoPhienFreeTrade
                    ? room.State.TurnState.PendingPlayers.FirstOrDefault() ?? string.Empty
                    : room.State.GetCurrentPlayer().Id;

                expired.Add(new PendingPhaseTimeout(room.Code, targetPlayerId, phase));
            }
        }

        return expired;
    }

    public IReadOnlyList<PendingBotTurn> GetReadyBotTurns(DateTimeOffset nowUtc)
    {
        var ready = new List<PendingBotTurn>();
        foreach (GameRoom room in _rooms.Values)
        {
            lock (room.SyncRoot)
            {
                if (room.State is null || room.State.TurnState.Phase == TurnPhase.Finished)
                {
                    continue;
                }

                int delayMs = Math.Max(200, 1200 / Math.Max(1, room.BotSpeed));
                if ((nowUtc - room.LastBotActionAtUtc).TotalMilliseconds < delayMs)
                {
                    continue;
                }

                string? botId = FindActingBotLocked(room, nowUtc);
                if (botId is not null)
                {
                    ready.Add(new PendingBotTurn(room.Code, botId));
                }
            }
        }

        return ready;
    }

    public async Task<bool> ExecuteBotStepAsync(string roomCode, string botPlayerId, CancellationToken cancellationToken = default)
    {
        if (!_rooms.TryGetValue(roomCode, out GameRoom? room))
        {
            return false;
        }

        ActionDispatchResult result;
        lock (room.SyncRoot)
        {
            if (room.State is null || room.State.TurnState.Phase == TurnPhase.Finished)
            {
                return false;
            }

            // Re-verify inside lock that this bot still has a legal move
            PlayerView view = _viewBuilder.BuildForPlayer(room.State, botPlayerId);
            if (view.LegalActions.Count == 0)
            {
                return false;
            }

            if (!room.BotsByPlayerId.TryGetValue(botPlayerId, out IBotPlayer? bot))
            {
                Player p = room.State.GetPlayer(botPlayerId);
                bot = _botFactory.Create("Normal", BotPersonality.ForClan(p.Clan.Id));
                room.BotsByPlayerId[botPlayerId] = bot;
            }

            if (!room.BotRngsByPlayerId.TryGetValue(botPlayerId, out IRng? botRng))
            {
                botRng = new DeterministicRng(room.State.Seed ^ StringComparer.Ordinal.GetHashCode(botPlayerId));
                room.BotRngsByPlayerId[botPlayerId] = botRng;
            }

            // GDD 14.4: Bot ONLY receives PlayerView, NEVER raw GameState!
            GameAction chosen = bot.ChooseAction(view, botRng);
            room.LastBotActionAtUtc = DateTimeOffset.UtcNow;
            result = ApplyDomainActionLocked(room, chosen, DateTimeOffset.UtcNow);
        }

        await BroadcastDispatchResultAsync(room.Code, result, cancellationToken);
        return result.Succeeded;
    }

    /// <summary>
    /// Allows tests to force a room's deadline into the past for deterministic TurnTimerService verification.
    /// </summary>
    public void ForcePhaseDeadlineForTesting(string roomCode, DateTimeOffset deadlineUtc)
    {
        GameRoom room = GetRoomOrThrow(roomCode);
        lock (room.SyncRoot)
        {
            room.PhaseDeadlineUtc = deadlineUtc;
        }
    }

    private ActionDispatchResult HandleChatLocked(GameRoom room, Player player, string rawMessage)
    {
        string text = rawMessage.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return new ActionDispatchResult(
                Succeeded: true,
                RawEvents: [],
                ViewsByPlayer: new Dictionary<string, PlayerViewDto>(),
                FilteredEventsByPlayer: new Dictionary<string, IReadOnlyList<GameEventDto>>());
        }

        if (text.Length > 240)
        {
            text = text[..240];
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        var chatEvent = new GameEventDto(
            Id: $"chat-{now.ToUnixTimeMilliseconds()}",
            Turn: room.State!.TurnState.TurnNumber,
            Timestamp: now.ToLocalTime().ToString("HH:mm:ss"),
            EventCode: "ChatMessage",
            ActorId: player.Id,
            ActorName: player.Name,
            ActorColor: player.Color,
            Category: "chat",
            Message: text,
            Payload: new Dictionary<string, string> { ["message"] = text });

        room.PublicLogs.Add(GameEventMapper.ToLogEntry(chatEvent));
        TrimPublicLogs(room);

        var views = BuildAllPlayerViewsLocked(room, now);
        var eventsByPlayer = room.State.Players.ToDictionary(
            p => p.Id,
            _ => (IReadOnlyList<GameEventDto>)[chatEvent],
            StringComparer.Ordinal);

        return new ActionDispatchResult(
            Succeeded: true,
            RawEvents: [],
            ViewsByPlayer: views,
            FilteredEventsByPlayer: eventsByPlayer);
    }

    private ActionDispatchResult ApplyDomainActionLocked(GameRoom room, GameAction action, DateTimeOffset nowUtc)
    {
        GameState state = room.State!;
        TurnPhase prevPhase = state.TurnState.Phase;
        string prevPlayerId = state.GetCurrentPlayer().Id;
        int prevSetupStep = state.TurnState.SetupStepIndex;

        ActionResult engineResult = _engine.Apply(state, action);

        room.ActionLog.Add(_serializer.SerializeAction(room.ActionLog.Count, action, nowUtc));
        room.EventLog.AddRange(engineResult.Events);

        foreach (GameEvent ev in engineResult.Events)
        {
            GameEvent? publicEv = _eventFilter.FilterForPlayer(ev, "__public__");
            if (publicEv is not null)
            {
                GameEventDto dto = GameEventMapper.ToDto(publicEv, state, nowUtc);
                room.PublicLogs.Add(GameEventMapper.ToLogEntry(dto));
            }
        }

        TrimPublicLogs(room);

        if (state.TurnState.Phase != prevPhase ||
            state.GetCurrentPlayer().Id != prevPlayerId ||
            state.TurnState.SetupStepIndex != prevSetupStep)
        {
            ResetPhaseTimerLocked(room, nowUtc);
            room.PendingHumanOfferId = null;
        }

        if (state.TurnState.Phase == TurnPhase.Finished)
        {
            room.FinishedAtUtc ??= nowUtc;
            if (!room.FinishedRecordPersisted)
            {
                room.FinishedRecordPersisted = true;
                GameRecord finishedRecord = BuildGameRecordLocked(room);
                _repository.SaveGame(finishedRecord);
            }
        }

        var viewsByPlayer = BuildAllPlayerViewsLocked(room, nowUtc);
        var filteredEventsByPlayer = new Dictionary<string, IReadOnlyList<GameEventDto>>(StringComparer.Ordinal);
        foreach (Player p in state.Players)
        {
            IReadOnlyList<GameEvent> visible = _eventFilter.FilterManyForPlayer(engineResult.Events, p.Id);
            filteredEventsByPlayer[p.Id] = visible
                .Select(ev => GameEventMapper.ToDto(ev, state, nowUtc))
                .ToArray();
        }

        return new ActionDispatchResult(
            Succeeded: engineResult.Succeeded,
            RawEvents: engineResult.Events,
            ViewsByPlayer: viewsByPlayer,
            FilteredEventsByPlayer: filteredEventsByPlayer,
            ErrorCode: engineResult.ErrorCode,
            ErrorMessage: engineResult.ErrorMessage);
    }

    private static void ValidatePlayerTurnAuthority(GameState state, string playerId, GameAction action)
    {
        // SetAway and Abandon can be submitted by any non-abandoned player at any time
        if (action is SetAwayAction or AbandonAction)
        {
            return;
        }

        // Responding to a pending trade offer targeting this player (or proposer self-cancelling) is allowed out-of-turn
        if (action is RespondTradeAction respond)
        {
            TradeOffer offer = state.GetTradeOffer(respond.OfferId);
            if (offer.Status == TradeOfferStatus.Pending)
            {
                if (offer.FromPlayerId == playerId && !respond.Accept)
                {
                    return;
                }

                if (offer.FromPlayerId != playerId &&
                    (string.IsNullOrWhiteSpace(offer.ToPlayerId) || offer.ToPlayerId == playerId))
                {
                    return;
                }
            }

            throw new InvalidMoveException(ErrorCode.NotYourTurn,
                $"Player {playerId} cannot respond to trade offer {respond.OfferId}.");
        }

        TurnPhase phase = state.TurnState.Phase;
        if (phase is TurnPhase.RollFirstPlayer or TurnPhase.NuocLonDiscard or TurnPhase.ChoPhienFreeTrade)
        {
            if (state.TurnState.PendingPlayers.Contains(playerId))
            {
                return;
            }

            throw new InvalidMoveException(ErrorCode.NotYourTurn,
                $"Player {playerId} is not pending in concurrent phase {phase}.");
        }

        if (state.GetCurrentPlayer().Id != playerId)
        {
            throw new InvalidMoveException(ErrorCode.NotYourTurn,
                $"It is currently {state.GetCurrentPlayer().Id}'s turn (phase: {phase}).");
        }
    }

    private string? FindActingBotLocked(GameRoom room, DateTimeOffset nowUtc)
    {
        GameState state = room.State!;
        TurnPhase phase = state.TurnState.Phase;

        // 1. Concurrent multi-player phases: pick first pending bot
        if (phase is TurnPhase.RollFirstPlayer or TurnPhase.NuocLonDiscard or TurnPhase.ChoPhienFreeTrade)
        {
            // During ChoPhienFreeTrade, let bots respond to pending offers before ending free trade
            if (phase == TurnPhase.ChoPhienFreeTrade)
            {
                string? responder = FindBotTradeResponder(state);
                if (responder is not null)
                {
                    return responder;
                }
            }

            foreach (string pid in state.TurnState.PendingPlayers)
            {
                Player p = state.GetPlayer(pid);
                if (IsControlledByBot(p))
                {
                    return pid;
                }
            }

            return null;
        }

        // 2. Trade phase: let bots respond to pending trade offers before current player moves
        if (phase == TurnPhase.Trade)
        {
            string? responder = FindBotTradeResponder(state);
            if (responder is not null)
            {
                return responder;
            }

            // Hold active bot for a brief grace window if it has a pending offer awaiting a human responder
            Player tradeActive = state.GetCurrentPlayer();
            if (IsControlledByBot(tradeActive))
            {
                TradeOffer? awaitingHuman = FindPendingOfferAwaitingHuman(state, tradeActive.Id);
                if (awaitingHuman is not null)
                {
                    if (!string.Equals(room.PendingHumanOfferId, awaitingHuman.Id, StringComparison.Ordinal))
                    {
                        room.PendingHumanOfferId = awaitingHuman.Id;
                        room.PendingHumanOfferSinceUtc = nowUtc;
                    }

                    const double humanTradeGraceSeconds = 12.0;
                    if ((nowUtc - room.PendingHumanOfferSinceUtc).TotalSeconds < humanTradeGraceSeconds)
                    {
                        return null;
                    }
                }
                else
                {
                    room.PendingHumanOfferId = null;
                }
            }
        }

        // 3. Sequential phases (Setup, RollDice, NuocLonMove, Trade, BuildAndAction, ChoPhienMarket)
        Player current = state.GetCurrentPlayer();
        return IsControlledByBot(current) ? current.Id : null;
    }

    private static TradeOffer? FindPendingOfferAwaitingHuman(GameState state, string proposerId)
    {
        foreach (TradeOffer offer in state.TradeOffers)
        {
            if (offer.Status != TradeOfferStatus.Pending || offer.FromPlayerId != proposerId)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(offer.ToPlayerId))
            {
                Player target = state.GetPlayer(offer.ToPlayerId);
                if (!IsControlledByBot(target) && target.IsActiveForTurn && !offer.HasDeclined(target.Id))
                {
                    return offer;
                }
            }
            else
            {
                bool hasPendingHuman = state.Players.Any(p =>
                    p.Id != offer.FromPlayerId &&
                    !IsControlledByBot(p) &&
                    p.IsActiveForTurn &&
                    !offer.HasDeclined(p.Id));
                if (hasPendingHuman)
                {
                    return offer;
                }
            }
        }

        return null;
    }

    private static string? FindBotTradeResponder(GameState state)
    {
        foreach (TradeOffer offer in state.TradeOffers)
        {
            if (offer.Status != TradeOfferStatus.Pending) continue;

            if (!string.IsNullOrWhiteSpace(offer.ToPlayerId))
            {
                Player target = state.GetPlayer(offer.ToPlayerId);
                if (IsControlledByBot(target) && !offer.HasDeclined(target.Id))
                {
                    return target.Id;
                }
            }
            else
            {
                Player? botTarget = state.Players.FirstOrDefault(p =>
                    p.Id != offer.FromPlayerId &&
                    IsControlledByBot(p) &&
                    !offer.HasDeclined(p.Id));
                if (botTarget is not null)
                {
                    return botTarget.Id;
                }
            }
        }

        return null;
    }

    private static bool IsControlledByBot(Player player) =>
        !player.IsAbandoned && (player.IsBot || player.Presence == PlayerPresence.BotTakeover);

    private Dictionary<string, PlayerViewDto> BuildAllPlayerViewsLocked(GameRoom room, DateTimeOffset nowUtc)
    {
        var result = new Dictionary<string, PlayerViewDto>(StringComparer.Ordinal);
        foreach (Player p in room.State!.Players)
        {
            result[p.Id] = BuildPlayerViewDtoLocked(room, p.Id, nowUtc);
        }

        return result;
    }

    private PlayerViewDto BuildPlayerViewDtoLocked(GameRoom room, string playerId, DateTimeOffset nowUtc)
    {
        GameState state = room.State!;
        PlayerView view = _viewBuilder.BuildForPlayer(state, playerId);

        int remaining = Math.Max(0, (int)Math.Ceiling((room.PhaseDeadlineUtc - nowUtc).TotalSeconds));
        int freeTradeRemaining = state.TurnState.Phase == TurnPhase.ChoPhienFreeTrade
            ? remaining
            : state.Config.ChoPhienFreeTradeSeconds;

        var botDiffs = room.Seats
            .Where(s => s.IsBot && !string.IsNullOrWhiteSpace(s.BotDifficultyDisplay))
            .ToDictionary(s => s.PlayerId, s => s.BotDifficultyDisplay!, StringComparer.Ordinal);

        var context = new RoomProjectionContext(
            RoomCode: room.Code,
            RoomName: room.Name,
            PhaseSecondsRemaining: remaining,
            PhaseSecondsTotal: room.PhaseTotalSeconds,
            ChoPhienFreeTradeSeconds: freeTradeRemaining,
            BotSpeed: room.BotSpeed,
            BotDifficulties: botDiffs,
            Logs: room.PublicLogs.ToArray());

        return PlayerViewMapper.ToDto(view, context);
    }

    private GameRecord BuildGameRecordLocked(GameRoom room)
    {
        GameState state = room.State!;
        double durationMinutes = Math.Max(0.1, (DateTimeOffset.UtcNow - room.StartedAtUtc).TotalMinutes);

        var summaries = state.Players
            .Select(p =>
            {
                VpBreakdown vp = _engine.Scoring.CalculateVp(state, p);
                return new PlayerSummaryRecord(
                    PlayerId: p.Id,
                    Name: p.Name,
                    Color: p.Color,
                    ClanId: p.Clan.Id,
                    IsBot: p.IsBot,
                    FinalVp: vp.TotalVp,
                    IsWinner: state.WinnerId == p.Id);
            })
            .ToArray();

        ClanId? winnerClan = state.WinnerId is not null
            ? state.GetPlayer(state.WinnerId).Clan.Id
            : null;

        string snapshotJson = _serializer.SerializeGameState(state);

        return new GameRecord(
            GameId: room.GameId,
            Seed: state.Seed,
            ConfigName: state.Config.ConfigName,
            ConfigVersion: state.Config.ConfigVersion,
            CreatedAtUtc: room.StartedAtUtc,
            WinnerId: state.WinnerId,
            WinnerClan: winnerClan,
            DurationMinutes: Math.Round(durationMinutes, 2),
            PlayersSummary: summaries,
            ActionLog: room.ActionLog.ToArray(),
            EventLog: room.EventLog.ToArray(),
            SnapshotJson: snapshotJson);
    }

    private void RebuildBotsLocked(GameRoom room, int seed)
    {
        room.BotsByPlayerId.Clear();
        room.BotRngsByPlayerId.Clear();

        foreach (Player p in room.State!.Players)
        {
            RoomSeat? seat = room.Seats.FirstOrDefault(s => s.PlayerId == p.Id);
            string strategyKey = seat?.BotStrategyKey ?? "Normal";
            if (!_botFactory.IsRegistered(strategyKey))
            {
                strategyKey = "Normal";
            }

            if (p.IsBot || room.AllowBotTakeover)
            {
                room.BotsByPlayerId[p.Id] = _botFactory.Create(strategyKey, BotPersonality.ForClan(p.Clan.Id));
                room.BotRngsByPlayerId[p.Id] = new DeterministicRng(unchecked(seed * 31 + StringComparer.Ordinal.GetHashCode(p.Id)));
            }
        }
    }

    private static void ResetPhaseTimerLocked(GameRoom room, DateTimeOffset nowUtc)
    {
        GameState state = room.State!;
        int durationSeconds = state.TurnState.Phase switch
        {
            TurnPhase.Trade => state.Config.Timers.TradeSeconds,
            TurnPhase.BuildAndAction => state.Config.Timers.BuildSeconds,
            TurnPhase.NuocLonDiscard => state.Config.Timers.DiscardSeconds,
            TurnPhase.ChoPhienFreeTrade => state.Config.ChoPhienFreeTradeSeconds,
            TurnPhase.ChoPhienMarket => state.Config.Timers.TradeSeconds,
            TurnPhase.NuocLonMove => state.Config.Timers.DiscardSeconds,
            TurnPhase.RollFirstPlayer => state.Config.Timers.DiscardSeconds,
            TurnPhase.Setup => state.Config.Timers.TradeSeconds,
            TurnPhase.RollDice => state.Config.Timers.DiscardSeconds,
            _ => 0
        };

        room.PhaseTotalSeconds = durationSeconds;
        room.PhaseDeadlineUtc = durationSeconds > 0
            ? nowUtc.AddSeconds(durationSeconds)
            : DateTimeOffset.MaxValue;
    }

    private async Task BroadcastDispatchResultAsync(string roomCode, ActionDispatchResult result, CancellationToken cancellationToken)
    {
        foreach ((string pid, IReadOnlyList<GameEventDto> events) in result.FilteredEventsByPlayer)
        {
            if (events.Count > 0)
            {
                await _broadcaster.SendPlayerEventsAsync(roomCode, pid, events, cancellationToken);
            }
        }

        foreach ((string pid, PlayerViewDto view) in result.ViewsByPlayer)
        {
            await _broadcaster.SendPlayerViewAsync(roomCode, pid, view, cancellationToken);
        }
    }

    private static void TrimPublicLogs(GameRoom room)
    {
        const int maxLogs = 100;
        if (room.PublicLogs.Count > maxLogs)
        {
            room.PublicLogs.RemoveRange(0, room.PublicLogs.Count - maxLogs);
        }
    }

    private static IReadOnlyList<BotSlotConfigDto> BuildBotSlots(
        CreateRoomRequestDto request,
        int maxBotsAllowed,
        HashSet<ClanId> usedClans)
    {
        var result = new List<BotSlotConfigDto>();
        if (request.Bots is { Count: > 0 })
        {
            foreach (BotSlotConfigDto slot in request.Bots.Take(maxBotsAllowed))
            {
                ClanId clan = usedClans.Add(slot.ClanId)
                    ? slot.ClanId
                    : PickNextUnusedClan(usedClans);
                result.Add(new BotSlotConfigDto(clan, slot.Difficulty));
            }

            return result;
        }

        int botCount = Math.Clamp(request.BotCount, 0, maxBotsAllowed);
        for (int i = 0; i < botCount; i++)
        {
            ClanId clan = PickNextUnusedClan(usedClans);
            result.Add(new BotSlotConfigDto(clan, request.BotDifficulty));
        }

        return result;
    }

    private static ClanId PickNextUnusedClan(HashSet<ClanId> usedClans)
    {
        foreach (ClanId clan in Enum.GetValues<ClanId>())
        {
            if (usedClans.Add(clan))
            {
                return clan;
            }
        }

        return ClanId.ThuongLai;
    }

    private static string MapDifficultyToFactoryKey(string? difficulty) =>
        (difficulty ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "de" or "dễ" or "easy" => "Easy",
            "kho" or "khó" or "hard" => "Hard",
            _ => "Normal"
        };

    private static string NormalizeDifficultyDisplay(string? difficulty) =>
        (difficulty ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "de" or "dễ" or "easy" => "De",
            "kho" or "khó" or "hard" => "Kho",
            _ => "Thuong"
        };

    private GameRoom GetRoomOrThrow(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode) || !_rooms.TryGetValue(roomCode.Trim(), out GameRoom? room))
        {
            throw new InvalidMoveException(ErrorCode.InvalidAction, $"Room '{roomCode}' was not found.");
        }

        return room;
    }

    private string GenerateRoomCode()
    {
        for (int attempt = 0; attempt < 32; attempt++)
        {
            int num = RandomNumberGenerator.GetInt32(1000, 9999);
            string code = $"LN{num}";
            if (!_rooms.ContainsKey(code))
            {
                return code;
            }
        }

        return $"LN{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    }

    private static RoomLobbyDto BuildRoomLobbyDtoLocked(GameRoom room)
    {
        var seats = room.Seats
            .Select(s => new RoomSeatDto(
                PlayerId: s.PlayerId,
                Name: s.Name,
                Color: s.Color,
                ClanId: s.ClanId,
                IsBot: s.IsBot,
                BotDifficulty: s.BotDifficultyDisplay,
                IsHost: string.Equals(s.PlayerId, room.HostPlayerId, StringComparison.Ordinal)))
            .ToArray();

        return new RoomLobbyDto(
            RoomCode: room.Code,
            RoomName: room.Name,
            HostPlayerId: room.HostPlayerId,
            HostName: room.HostName,
            MaxPlayers: room.MaxPlayers,
            Timers: new TimerSettingsDto(
                room.Config.Timers.TradeSeconds,
                room.Config.Timers.BuildSeconds,
                room.Config.Timers.DiscardSeconds),
            AllowBotTakeover: room.AllowBotTakeover,
            Status: room.Status,
            Seats: seats,
            ConfigName: room.Config.ConfigName,
            VictoryPointsToWin: room.Config.VictoryPointsToWin,
            IsPrivate: room.IsPrivate,
            IsQuickMatch: room.IsQuickMatch);
    }

    private static string PickNextUnusedColor(List<RoomSeat> seats)
    {
        foreach (string c in SeatColors)
        {
            if (seats.All(s => !string.Equals(s.Color, c, StringComparison.OrdinalIgnoreCase)))
            {
                return c;
            }
        }

        return SeatColors[seats.Count % SeatColors.Length];
    }

    private sealed record RoomSeat(
        string PlayerId,
        string Name,
        string Color,
        ClanId ClanId,
        bool IsBot,
        string? BotDifficultyDisplay,
        string? BotStrategyKey);

    private sealed class GameRoom
    {
        private int _seatSequence;
        public object SyncRoot { get; } = new();
        public string Code { get; }
        public string Name { get; }
        public string HostName { get; set; }
        public string HostPlayerId { get; set; } = "p1";
        public int MaxPlayers { get; }
        public GameConfig Config { get; }
        public bool AllowBotTakeover { get; }
        public bool IsPrivate { get; }
        public bool IsQuickMatch { get; }
        public bool IsClosed { get; set; }
        public DateTimeOffset CreatedAtUtc { get; } = DateTimeOffset.UtcNow;
        public IReadOnlyList<HoiLangType>? PinnedHoiLangs { get; }
        public List<RoomSeat> Seats { get; } = [];
        public string Status =>
            State is null
                ? "Waiting"
                : State.TurnState.Phase == TurnPhase.Finished
                    ? "Finished"
                    : "InGame";

        public string AllocateSeatPlayerId()
        {
            _seatSequence++;
            return $"p{_seatSequence}";
        }

        public void SyncSeatSequence(int seatCount)
        {
            if (seatCount > _seatSequence)
            {
                _seatSequence = seatCount;
            }
        }
        public GameState? State { get; set; }
        public string GameId { get; set; } = string.Empty;
        public DateTimeOffset StartedAtUtc { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? FinishedAtUtc { get; set; }
        public DateTimeOffset PhaseDeadlineUtc { get; set; } = DateTimeOffset.MaxValue;
        public int PhaseTotalSeconds { get; set; }
        public DateTimeOffset LastBotActionAtUtc { get; set; } = DateTimeOffset.MinValue;
        public string? PendingHumanOfferId { get; set; }
        public DateTimeOffset PendingHumanOfferSinceUtc { get; set; } = DateTimeOffset.MinValue;
        public int BotSpeed { get; set; } = 1;
        public bool FinishedRecordPersisted { get; set; }
        public List<SerializedActionEntry> ActionLog { get; } = [];
        public List<GameEvent> EventLog { get; } = [];
        public List<GameLogEntryDto> PublicLogs { get; } = [];
        public Dictionary<string, IBotPlayer> BotsByPlayerId { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, IRng> BotRngsByPlayerId { get; } = new(StringComparer.Ordinal);

        public GameRoom(
            string code,
            string name,
            string hostName,
            int maxPlayers,
            GameConfig config,
            bool allowBotTakeover,
            IReadOnlyList<HoiLangType>? pinnedHoiLangs = null,
            bool isPrivate = false,
            bool isQuickMatch = false)
        {
            Code = code;
            Name = name;
            HostName = hostName;
            MaxPlayers = maxPlayers;
            Config = config;
            AllowBotTakeover = allowBotTakeover;
            PinnedHoiLangs = pinnedHoiLangs;
            IsPrivate = isPrivate;
            IsQuickMatch = !isPrivate && isQuickMatch;
        }
    }
}
