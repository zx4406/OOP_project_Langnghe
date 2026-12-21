using LangNghe.Core.Common;

namespace LangNghe.Infrastructure.Persistence;

/// <summary>
/// Thread-safe in-memory repository storing checksummed envelopes via GameSaveSerializer.
/// Ideal for fast unit tests and isolated headless simulations.
/// </summary>
public sealed class InMemoryGameRepository : IGameRepository
{
    private readonly object _sync = new();
    private readonly Dictionary<string, string> _envelopesByGameId = new(StringComparer.Ordinal);
    private readonly GameSaveSerializer _serializer;

    public InMemoryGameRepository(GameSaveSerializer? serializer = null)
    {
        _serializer = serializer ?? new GameSaveSerializer();
    }

    public void SaveGame(GameRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        string envelope = _serializer.SerializeRecord(record);
        lock (_sync)
        {
            _envelopesByGameId[record.GameId] = envelope;
        }
    }

    public GameRecord? LoadGame(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return null;

        string? envelope;
        lock (_sync)
        {
            _envelopesByGameId.TryGetValue(gameId, out envelope);
        }

        return envelope is null ? null : _serializer.DeserializeRecord(envelope);
    }

    public IReadOnlyList<ReplaySummary> ListGames(int limit = 50)
    {
        List<GameRecord> records = LoadAllRecords();
        return records
            .OrderByDescending(r => r.CreatedAtUtc)
            .Take(Math.Max(1, limit))
            .Select(r => new ReplaySummary(
                r.GameId,
                r.Seed,
                r.ConfigName,
                r.ConfigVersion,
                r.CreatedAtUtc,
                r.IsFinished,
                r.WinnerId,
                r.WinnerClan,
                r.DurationMinutes,
                r.ActionLog.Count,
                r.PlayersSummary))
            .ToArray();
    }

    public IReadOnlyList<HighScoreEntry> GetHighScores(int limit = 20)
    {
        List<GameRecord> finished = LoadAllRecords().Where(r => r.IsFinished).ToList();

        return finished
            .SelectMany(r => r.PlayersSummary.Where(p => !p.IsBot).Select(p => (Record: r, Player: p)))
            .GroupBy(x => x.Player.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                int played = g.Count();
                int wins = g.Count(x => x.Player.IsWinner);
                ClanId favoriteClan = g
                    .GroupBy(x => x.Player.ClanId)
                    .OrderByDescending(cg => cg.Count())
                    .First().Key;
                return new HighScoreEntry(
                    PlayerName: g.First().Player.Name,
                    FavoriteClan: favoriteClan,
                    GamesPlayed: played,
                    Wins: wins,
                    WinRatePercent: played > 0 ? Math.Round(wins * 100.0 / played, 1) : 0.0,
                    BestVp: g.Max(x => x.Player.FinalVp),
                    AverageVp: Math.Round(g.Average(x => x.Player.FinalVp), 2),
                    LastPlayedUtc: g.Max(x => x.Record.CreatedAtUtc));
            })
            .OrderByDescending(h => h.Wins)
            .ThenByDescending(h => h.WinRatePercent)
            .ThenByDescending(h => h.BestVp)
            .Take(Math.Max(1, limit))
            .ToArray();
    }

    public IReadOnlyList<ClanWinStat> GetClanStats()
    {
        List<GameRecord> finished = LoadAllRecords().Where(r => r.IsFinished).ToList();
        var entriesByClan = finished
            .SelectMany(r => r.PlayersSummary)
            .GroupBy(p => p.ClanId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var stats = new List<ClanWinStat>();
        foreach (ClanId clan in Enum.GetValues<ClanId>())
        {
            if (entriesByClan.TryGetValue(clan, out List<PlayerSummaryRecord>? list) && list.Count > 0)
            {
                int wins = list.Count(p => p.IsWinner);
                stats.Add(new ClanWinStat(
                    ClanId: clan,
                    GamesPlayed: list.Count,
                    Wins: wins,
                    WinRatePercent: Math.Round(wins * 100.0 / list.Count, 1),
                    AverageVp: Math.Round(list.Average(p => p.FinalVp), 2)));
            }
            else
            {
                stats.Add(new ClanWinStat(clan, 0, 0, 0.0, 0.0));
            }
        }

        return stats;
    }

    public bool DeleteGame(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return false;
        lock (_sync)
        {
            return _envelopesByGameId.Remove(gameId);
        }
    }

    private List<GameRecord> LoadAllRecords()
    {
        string[] envelopes;
        lock (_sync)
        {
            envelopes = _envelopesByGameId.Values.ToArray();
        }

        return envelopes.Select(_serializer.DeserializeRecord).ToList();
    }
}
