using LangNghe.Core.Common;
using LangNghe.Core.Messages;

namespace LangNghe.Infrastructure.Persistence;

public sealed record PlayerSummaryRecord(
    string PlayerId,
    string Name,
    string Color,
    ClanId ClanId,
    bool IsBot,
    int FinalVp,
    bool IsWinner);

public sealed record SerializedActionEntry(
    int Index,
    string ActionType,
    string PlayerId,
    string PayloadJson,
    DateTimeOffset TimestampUtc);

/// <summary>
/// Persistent match record storing seed, config version, player summaries,
/// full ActionLog/EventLog for deterministic replay, and serialized state snapshot.
/// </summary>
public sealed record GameRecord(
    string GameId,
    int Seed,
    string ConfigName,
    string ConfigVersion,
    DateTimeOffset CreatedAtUtc,
    string? WinnerId,
    ClanId? WinnerClan,
    double DurationMinutes,
    IReadOnlyList<PlayerSummaryRecord> PlayersSummary,
    IReadOnlyList<SerializedActionEntry> ActionLog,
    IReadOnlyList<GameEvent> EventLog,
    string SnapshotJson)
{
    public bool IsFinished => !string.IsNullOrWhiteSpace(WinnerId);
}

public sealed record ReplaySummary(
    string GameId,
    int Seed,
    string ConfigName,
    string ConfigVersion,
    DateTimeOffset CreatedAtUtc,
    bool IsFinished,
    string? WinnerId,
    ClanId? WinnerClan,
    double DurationMinutes,
    int ActionCount,
    IReadOnlyList<PlayerSummaryRecord> PlayersSummary);

public sealed record HighScoreEntry(
    string PlayerName,
    ClanId FavoriteClan,
    int GamesPlayed,
    int Wins,
    double WinRatePercent,
    int BestVp,
    double AverageVp,
    DateTimeOffset LastPlayedUtc);

public sealed record ClanWinStat(
    ClanId ClanId,
    int GamesPlayed,
    int Wins,
    double WinRatePercent,
    double AverageVp);
