using LangNghe.Core.Common;

namespace LangNghe.Server.Dtos;

public sealed record BotSlotConfigDto(
    ClanId ClanId,
    string Difficulty = "Thuong");

public sealed record TimerSettingsDto(
    int Trade = 60,
    int Build = 90,
    int Discard = 30);

public sealed record CreateRoomRequestDto(
    string? RoomName = null,
    string? PlayerName = null,
    ClanId ClanId = ClanId.LyTruong,
    int MaxPlayers = 4,
    int BotCount = 0,
    string BotDifficulty = "Thuong",
    IReadOnlyList<BotSlotConfigDto>? Bots = null,
    TimerSettingsDto? Timers = null,
    bool AllowBotTakeover = true,
    bool AutoStart = false,
    bool StartAtRollFirst = true,
    string? ConfigVariant = "default",
    int? ChoPhienIntervalRounds = null,
    IReadOnlyList<HoiLangType>? PinnedHoiLangs = null,
    bool IsPrivate = false,
    bool IsQuickMatch = false);

public sealed record QuickMatchRequestDto(
    string? PlayerName = null,
    ClanId ClanId = ClanId.LyTruong,
    int MaxPlayers = 4,
    string? ConfigVariant = null);

public sealed record PluginStatusDto(
    IReadOnlyList<Application.LoadedPluginInfo> LoadedPlugins,
    IReadOnlyList<string> Errors,
    int RegisteredHuongUocCount,
    IReadOnlyList<string> RegisteredBotStrategies);

public sealed record RuleVariantDto(
    string Key,
    string Name,
    string Version,
    int VictoryPointsToWin,
    int TradeSeconds,
    int BuildSeconds,
    int DiscardSeconds);

public sealed record SavedGameSummaryDto(
    string GameId,
    string RoomCode,
    string ConfigName,
    string PlayedAt,
    bool IsFinished,
    int TurnCount,
    int PlayerCount,
    string SummaryLabel);

public sealed record JoinRoomRequestDto(
    string? PlayerName = null,
    ClanId ClanId = ClanId.ThuongLai);

public sealed record AddBotToRoomRequestDto(
    ClanId? ClanId = null,
    string Difficulty = "Thuong");

public sealed record RoomSeatDto(
    string PlayerId,
    string Name,
    string Color,
    ClanId ClanId,
    bool IsBot,
    string? BotDifficulty,
    bool IsHost);

public sealed record RoomLobbyDto(
    string RoomCode,
    string RoomName,
    string HostPlayerId,
    string HostName,
    int MaxPlayers,
    TimerSettingsDto Timers,
    bool AllowBotTakeover,
    string Status,
    IReadOnlyList<RoomSeatDto> Seats,
    string ConfigName = "default-rules",
    int VictoryPointsToWin = 10,
    bool IsPrivate = false,
    bool IsQuickMatch = false);

public sealed record RoomSessionResponseDto(
    string RoomCode,
    string PlayerId,
    string Token,
    string Status,
    PlayerViewDto? View = null,
    RoomLobbyDto? Lobby = null);

public sealed record RoomListingDto(
    string Code,
    string Name,
    string Host,
    string Mode,
    int PlayersCount,
    int MaxPlayers,
    TimerSettingsDto Timers,
    bool HasBots,
    string Status,
    bool IsPrivate = false,
    bool IsQuickMatch = false);

public sealed record SaveGameResponseDto(
    string SaveId,
    string RoomCode,
    string SavedAt);

public sealed record LoadGameRequestDto(
    string? SaveId = null);

public sealed record LeaderboardEntryDto(
    int Rank,
    string PlayerName,
    ClanId FavoriteClan,
    int Matches,
    int Wins,
    double WinRate,
    double AvgVp,
    double AvgDurationMin,
    int Elo);

public sealed record ClanBalanceStatDto(
    ClanId ClanId,
    string Name,
    string BotName,
    int SimulatedGames,
    double WinRate,
    double AvgScore);

public sealed record LiveTelemetryDto(
    long TotalEventsObserved,
    long DiceRollsObserved,
    long BuildsObserved,
    long TradesObserved,
    long VictoriesObserved);

public sealed record StatsResponseDto(
    int TotalSimulatedGames,
    double AvgDurationMin,
    double HardVsEasyWinRate,
    IReadOnlyList<LeaderboardEntryDto> Leaderboard,
    IReadOnlyList<ClanBalanceStatDto> ClanBalance,
    LiveTelemetryDto? LiveTelemetry = null);

public sealed record ReplaySummaryDto(
    string GameId,
    string RoomCode,
    string PlayedAt,
    string WinnerName,
    ClanId WinnerClan,
    int TotalTurns,
    int TotalRounds,
    int PlayerCount,
    int Seed);

public sealed record ReplayStepDto(
    int StepIndex,
    int Turn,
    int Round,
    TurnPhase Phase,
    string ActorName,
    string ActorColor,
    string ActionType,
    string EventSummary,
    int[]? Dice,
    IReadOnlyDictionary<string, int> VpSnapshot,
    string? HighlightHexId,
    IReadOnlyList<VertexBuildingDto>? Buildings = null,
    IReadOnlyList<EdgePieceDto>? Edges = null,
    string? NuocLonTileId = null,
    IReadOnlyDictionary<string, string>? DikeOwners = null);

public sealed record ReplayDetailDto(
    ReplaySummaryDto Summary,
    PlayerViewDto? InitialView,
    IReadOnlyList<ReplayStepDto> Steps);
