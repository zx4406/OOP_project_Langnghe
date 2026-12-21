using LangNghe.Core.Common;
using LangNghe.Infrastructure.Persistence;
using LangNghe.Server.Application;
using LangNghe.Server.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace LangNghe.Server.Controllers;

[ApiController]
[Route("api/stats")]
public sealed class StatsController : ControllerBase
{
    private static readonly IReadOnlyDictionary<ClanId, (string Name, string BotName)> ClanLabels =
        new Dictionary<ClanId, (string Name, string BotName)>
        {
            [ClanId.LyTruong] = ("Dòng họ Lý trưởng", "Bác Tư"),
            [ClanId.ThuongLai] = ("Dòng họ Thương lái", "Cô Ba"),
            [ClanId.ThoCa] = ("Dòng họ Thợ cả", "Chú Năm"),
            [ClanId.ChaiLuoi] = ("Dòng họ Chài lưới", "Cậu Sáu"),
            [ClanId.TamTang] = ("Dòng họ Tằm tang", "Dì Bảy")
        };

    private readonly IGameRepository _repository;
    private readonly MatchTelemetryObserver? _telemetryObserver;

    public StatsController(
        IGameRepository repository,
        MatchTelemetryObserver? telemetryObserver = null)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _telemetryObserver = telemetryObserver;
    }

    [HttpGet]
    public ActionResult<StatsResponseDto> GetStats()
    {
        IReadOnlyList<ReplaySummary> recentGames = _repository.ListGames(limit: 200);
        IReadOnlyList<HighScoreEntry> highScores = _repository.GetHighScores(limit: 20);
        IReadOnlyList<ClanWinStat> rawClanStats = _repository.GetClanStats();

        var finishedGames = recentGames.Where(g => g.IsFinished).ToList();
        double avgDuration = finishedGames.Count > 0
            ? Math.Round(finishedGames.Average(g => g.DurationMinutes), 1)
            : 0.0;

        var leaderboard = highScores
            .Select((entry, index) => new LeaderboardEntryDto(
                Rank: index + 1,
                PlayerName: entry.PlayerName,
                FavoriteClan: entry.FavoriteClan,
                Matches: entry.GamesPlayed,
                Wins: entry.Wins,
                WinRate: Math.Round(entry.WinRatePercent, 1),
                AvgVp: Math.Round(entry.AverageVp, 1),
                AvgDurationMin: avgDuration,
                Elo: 1100 + entry.Wins * 28 + (int)Math.Round(entry.AverageVp * 15)))
            .ToArray();

        var clanStatsById = rawClanStats.ToDictionary(s => s.ClanId);
        var clanBalance = Enum.GetValues<ClanId>()
            .Select(clanId =>
            {
                (string displayName, string botName) = ClanLabels[clanId];
                if (clanStatsById.TryGetValue(clanId, out ClanWinStat? stat))
                {
                    return new ClanBalanceStatDto(
                        ClanId: clanId,
                        Name: displayName,
                        BotName: botName,
                        SimulatedGames: stat.GamesPlayed,
                        WinRate: Math.Round(stat.WinRatePercent, 1),
                        AvgScore: Math.Round(stat.AverageVp, 1));
                }

                return new ClanBalanceStatDto(
                    ClanId: clanId,
                    Name: displayName,
                    BotName: botName,
                    SimulatedGames: 0,
                    WinRate: 0.0,
                    AvgScore: 0.0);
            })
            .ToArray();

        int hardVsEasyGames = 0;
        int hardWins = 0;
        foreach (ReplaySummary game in finishedGames)
        {
            bool hasHardBot = game.PlayersSummary.Any(p => p.IsBot && IsHardBotName(p.Name));
            bool hasEasyBot = game.PlayersSummary.Any(p => p.IsBot && IsEasyBotName(p.Name));
            if (hasHardBot && hasEasyBot)
            {
                hardVsEasyGames++;
                if (game.PlayersSummary.Any(p => p.IsBot && p.IsWinner && IsHardBotName(p.Name)))
                {
                    hardWins++;
                }
            }
        }

        double hardVsEasyWinRate = hardVsEasyGames > 0
            ? Math.Round(hardWins * 100.0 / hardVsEasyGames, 1)
            : 0.0;

        return Ok(new StatsResponseDto(
            TotalSimulatedGames: finishedGames.Count,
            AvgDurationMin: avgDuration,
            HardVsEasyWinRate: hardVsEasyWinRate,
            Leaderboard: leaderboard,
            ClanBalance: clanBalance,
            LiveTelemetry: _telemetryObserver?.GetSnapshot()));
    }

    private static bool IsHardBotName(string name) =>
        name.Contains("(Hard)", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("(Khó)", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("(Kho)", StringComparison.OrdinalIgnoreCase);

    private static bool IsEasyBotName(string name) =>
        name.Contains("(Easy)", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("(Dễ)", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("(De)", StringComparison.OrdinalIgnoreCase);
}
