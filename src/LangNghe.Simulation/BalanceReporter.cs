using System.Globalization;
using System.Text;
using LangNghe.Core.Common;

namespace LangNghe.Simulation;

public sealed record PlayerSimulationOutcome(
    string PlayerId,
    ClanId ClanId,
    string Difficulty,
    int FinalVp,
    bool IsWinner);

public sealed record GameSimulationResult(
    int GameIndex,
    int Seed,
    bool CompletedNormally,
    string? WinnerId,
    ClanId? WinnerClan,
    string? WinnerDifficulty,
    int TotalTurns,
    int TotalRounds,
    int TotalActions,
    double EstimatedDurationMinutes,
    IReadOnlyList<PlayerSimulationOutcome> Players);

public sealed record ClanBalanceMetric(
    ClanId ClanId,
    int Appearances,
    int Wins,
    double WinRatePercent,
    bool WithinTarget20To30,
    double AverageVp);

public sealed record DifficultyBalanceMetric(
    string Difficulty,
    int Appearances,
    int Wins,
    double WinRatePercent,
    double AverageVp);

public sealed record BalanceReportSummary(
    int TotalGames,
    int CompletedGames,
    double CompletionRatePercent,
    double AverageTurns,
    double AverageRounds,
    double AverageEstimatedDurationMinutes,
    IReadOnlyList<ClanBalanceMetric> ClanMetrics,
    IReadOnlyList<DifficultyBalanceMetric> DifficultyMetrics,
    double? HardVsEasyWinRatePercent,
    bool? HardBeatsEasyTarget70);

/// <summary>
/// Aggregates headless simulation outcomes against GDD Section 14.5 balance targets:
/// - Per-clan win rate target: 20% - 30%
/// - Hard vs Easy win rate target: > 70%
/// - Average turns &amp; simulated duration (target 45 - 90 min equivalent)
/// Supports clean CSV export for further analysis.
/// </summary>
public sealed class BalanceReporter
{
    public const double EstimatedMinutesPerTurn = 1.15;

    private readonly List<GameSimulationResult> _results = [];

    public IReadOnlyList<GameSimulationResult> Results => _results;

    public void AddResult(GameSimulationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        _results.Add(result);
    }

    public BalanceReportSummary BuildSummary()
    {
        int total = _results.Count;
        List<GameSimulationResult> completed = _results.Where(r => r.CompletedNormally).ToList();
        int completedCount = completed.Count;

        double avgTurns = completedCount > 0 ? completed.Average(r => r.TotalTurns) : 0.0;
        double avgRounds = completedCount > 0 ? completed.Average(r => r.TotalRounds) : 0.0;
        double avgDuration = completedCount > 0 ? completed.Average(r => r.EstimatedDurationMinutes) : 0.0;

        var allOutcomes = completed.SelectMany(r => r.Players).ToList();

        var clanMetrics = new List<ClanBalanceMetric>();
        foreach (ClanId clan in Enum.GetValues<ClanId>())
        {
            List<PlayerSimulationOutcome> entries = allOutcomes.Where(o => o.ClanId == clan).ToList();
            int apps = entries.Count;
            int wins = entries.Count(e => e.IsWinner);
            double rate = apps > 0 ? wins * 100.0 / apps : 0.0;
            double avgVp = apps > 0 ? entries.Average(e => e.FinalVp) : 0.0;
            clanMetrics.Add(new ClanBalanceMetric(
                clan,
                apps,
                wins,
                Math.Round(rate, 2),
                WithinTarget20To30: apps > 0 && rate >= 20.0 && rate <= 30.0,
                Math.Round(avgVp, 2)));
        }

        var difficultyMetrics = allOutcomes
            .GroupBy(o => o.Difficulty, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                int apps = g.Count();
                int wins = g.Count(x => x.IsWinner);
                double rate = apps > 0 ? wins * 100.0 / apps : 0.0;
                return new DifficultyBalanceMetric(
                    Difficulty: g.First().Difficulty,
                    Appearances: apps,
                    Wins: wins,
                    WinRatePercent: Math.Round(rate, 2),
                    AverageVp: Math.Round(g.Average(x => x.FinalVp), 2));
            })
            .ToArray();

        // Compute Hard vs Easy matchup win rate across games containing both Hard and Easy bots
        List<GameSimulationResult> hardVsEasyGames = completed
            .Where(g => g.Players.Any(p => p.Difficulty.Equals("Hard", StringComparison.OrdinalIgnoreCase)) &&
                        g.Players.Any(p => p.Difficulty.Equals("Easy", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        double? hardVsEasyRate = null;
        bool? hardMeetsTarget = null;
        if (hardVsEasyGames.Count > 0)
        {
            int hardWins = hardVsEasyGames.Count(g =>
                string.Equals(g.WinnerDifficulty, "Hard", StringComparison.OrdinalIgnoreCase));
            hardVsEasyRate = Math.Round(hardWins * 100.0 / hardVsEasyGames.Count, 2);
            hardMeetsTarget = hardVsEasyRate > 70.0;
        }

        return new BalanceReportSummary(
            TotalGames: total,
            CompletedGames: completedCount,
            CompletionRatePercent: total > 0 ? Math.Round(completedCount * 100.0 / total, 2) : 0.0,
            AverageTurns: Math.Round(avgTurns, 2),
            AverageRounds: Math.Round(avgRounds, 2),
            AverageEstimatedDurationMinutes: Math.Round(avgDuration, 2),
            ClanMetrics: clanMetrics,
            DifficultyMetrics: difficultyMetrics,
            HardVsEasyWinRatePercent: hardVsEasyRate,
            HardBeatsEasyTarget70: hardMeetsTarget);
    }

    public string FormatConsoleReport()
    {
        BalanceReportSummary s = BuildSummary();
        var sb = new StringBuilder();
        sb.AppendLine("================ LANG NGHE BALANCE SIMULATION REPORT ================");
        sb.AppendLine(FormattableString.Invariant(
            $"Games: {s.CompletedGames}/{s.TotalGames} completed ({s.CompletionRatePercent:F1}%) | Avg Turns: {s.AverageTurns:F1} | Avg Rounds: {s.AverageRounds:F1} | Est. Duration: {s.AverageEstimatedDurationMinutes:F1} min"));
        sb.AppendLine();
        sb.AppendLine("Per-Clan Win Rates (GDD 14.5 target: 20% - 30%):");
        sb.AppendLine("  Clan        Appearances   Wins   WinRate%   AvgVP   Target(20-30%)");
        foreach (ClanBalanceMetric cm in s.ClanMetrics)
        {
            string status = cm.Appearances == 0 ? "N/A" : (cm.WithinTarget20To30 ? "PASS" : "TUNE");
            sb.AppendLine(FormattableString.Invariant(
                $"  {cm.ClanId,-11} {cm.Appearances,11}   {cm.Wins,4}   {cm.WinRatePercent,7:F1}%   {cm.AverageVp,5:F2}   {status}"));
        }

        sb.AppendLine();
        sb.AppendLine("Per-Difficulty Stats:");
        sb.AppendLine("  Difficulty  Appearances   Wins   WinRate%   AvgVP");
        foreach (DifficultyBalanceMetric dm in s.DifficultyMetrics)
        {
            sb.AppendLine(FormattableString.Invariant(
                $"  {dm.Difficulty,-11} {dm.Appearances,11}   {dm.Wins,4}   {dm.WinRatePercent,7:F1}%   {dm.AverageVp,5:F2}"));
        }

        if (s.HardVsEasyWinRatePercent.HasValue)
        {
            string targetStatus = s.HardBeatsEasyTarget70 == true ? "PASS (>70%)" : "BELOW 70%";
            sb.AppendLine();
            sb.AppendLine(FormattableString.Invariant(
                $"Hard vs Easy Win Rate: {s.HardVsEasyWinRatePercent.Value:F1}% [{targetStatus}]"));
        }

        sb.AppendLine("=====================================================================");
        return sb.ToString();
    }

    public void ExportCsv(string outputPath)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("CSV output path is required.", nameof(outputPath));
        }

        string? dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var sb = new StringBuilder();
        sb.AppendLine("GameIndex,Seed,CompletedNormally,WinnerId,WinnerClan,WinnerDifficulty,TotalTurns,TotalRounds,TotalActions,EstimatedDurationMinutes");

        foreach (GameSimulationResult r in _results)
        {
            sb.AppendLine(string.Join(",",
                r.GameIndex.ToString(CultureInfo.InvariantCulture),
                r.Seed.ToString(CultureInfo.InvariantCulture),
                r.CompletedNormally ? "true" : "false",
                r.WinnerId ?? string.Empty,
                r.WinnerClan?.ToString() ?? string.Empty,
                r.WinnerDifficulty ?? string.Empty,
                r.TotalTurns.ToString(CultureInfo.InvariantCulture),
                r.TotalRounds.ToString(CultureInfo.InvariantCulture),
                r.TotalActions.ToString(CultureInfo.InvariantCulture),
                r.EstimatedDurationMinutes.ToString("F2", CultureInfo.InvariantCulture)));
        }

        File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
    }
}
