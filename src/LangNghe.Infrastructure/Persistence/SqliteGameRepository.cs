using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using Microsoft.Data.Sqlite;

namespace LangNghe.Infrastructure.Persistence;

/// <summary>
/// Real SQLite local .db persistence storing saved games (SHA-256 checksummed envelopes),
/// HighScore leaderboard, Clan win-rate statistics, and full Replay Action/Event logs.
/// Uses relative default path ("data/langnghe.db") with zero hard-coded absolute paths.
/// </summary>
public sealed class SqliteGameRepository : IGameRepository
{
    public const string DefaultRelativeDatabasePath = "data/langnghe.db";

    private static readonly JsonSerializerOptions SummaryJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _connectionString;
    private readonly GameSaveSerializer _serializer;
    private readonly bool _isInMemory;
    private readonly object _writeLock = new();

    public SqliteGameRepository(string? databasePath = null, GameSaveSerializer? serializer = null)
    {
        _serializer = serializer ?? new GameSaveSerializer();
        string targetPath = string.IsNullOrWhiteSpace(databasePath)
            ? DefaultRelativeDatabasePath
            : databasePath;

        _isInMemory = string.Equals(targetPath, ":memory:", StringComparison.OrdinalIgnoreCase);
        if (!_isInMemory)
        {
            string? dir = Path.GetDirectoryName(Path.GetFullPath(targetPath));
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = targetPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString();

        EnsureSchema();
    }

    public void SaveGame(GameRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        string envelopeJson = _serializer.SerializeRecord(record);
        string playersSummaryJson = JsonSerializer.Serialize(record.PlayersSummary, SummaryJsonOptions);
        string createdIso = record.CreatedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        string updatedIso = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

        lock (_writeLock)
        {
            using SqliteConnection conn = OpenConnection();
            using SqliteTransaction tx = conn.BeginTransaction();

            using (SqliteCommand cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO Games (
                        GameId, Seed, ConfigName, ConfigVersion, CreatedAtUtc, UpdatedAtUtc,
                        IsFinished, WinnerId, WinnerClan, DurationMinutes, ActionCount,
                        PlayersSummaryJson, EnvelopeJson
                    )
                    VALUES (
                        @gameId, @seed, @configName, @configVersion, @createdAt, @updatedAt,
                        @isFinished, @winnerId, @winnerClan, @durationMinutes, @actionCount,
                        @playersSummaryJson, @envelopeJson
                    )
                    ON CONFLICT(GameId) DO UPDATE SET
                        Seed = excluded.Seed,
                        ConfigName = excluded.ConfigName,
                        ConfigVersion = excluded.ConfigVersion,
                        UpdatedAtUtc = excluded.UpdatedAtUtc,
                        IsFinished = excluded.IsFinished,
                        WinnerId = excluded.WinnerId,
                        WinnerClan = excluded.WinnerClan,
                        DurationMinutes = excluded.DurationMinutes,
                        ActionCount = excluded.ActionCount,
                        PlayersSummaryJson = excluded.PlayersSummaryJson,
                        EnvelopeJson = excluded.EnvelopeJson;
                    """;
                cmd.Parameters.AddWithValue("@gameId", record.GameId);
                cmd.Parameters.AddWithValue("@seed", record.Seed);
                cmd.Parameters.AddWithValue("@configName", record.ConfigName);
                cmd.Parameters.AddWithValue("@configVersion", record.ConfigVersion);
                cmd.Parameters.AddWithValue("@createdAt", createdIso);
                cmd.Parameters.AddWithValue("@updatedAt", updatedIso);
                cmd.Parameters.AddWithValue("@isFinished", record.IsFinished ? 1 : 0);
                cmd.Parameters.AddWithValue("@winnerId", (object?)record.WinnerId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@winnerClan", record.WinnerClan.HasValue ? record.WinnerClan.Value.ToString() : DBNull.Value);
                cmd.Parameters.AddWithValue("@durationMinutes", record.DurationMinutes);
                cmd.Parameters.AddWithValue("@actionCount", record.ActionLog.Count);
                cmd.Parameters.AddWithValue("@playersSummaryJson", playersSummaryJson);
                cmd.Parameters.AddWithValue("@envelopeJson", envelopeJson);
                cmd.ExecuteNonQuery();
            }

            using (SqliteCommand delCmd = conn.CreateCommand())
            {
                delCmd.Transaction = tx;
                delCmd.CommandText = "DELETE FROM PlayerMatchResults WHERE GameId = @gameId;";
                delCmd.Parameters.AddWithValue("@gameId", record.GameId);
                delCmd.ExecuteNonQuery();
            }

            if (record.IsFinished)
            {
                foreach (PlayerSummaryRecord player in record.PlayersSummary)
                {
                    using SqliteCommand insPlayer = conn.CreateCommand();
                    insPlayer.Transaction = tx;
                    insPlayer.CommandText = """
                        INSERT INTO PlayerMatchResults (
                            GameId, PlayerId, PlayerName, ClanId, IsBot, FinalVp, IsWinner, PlayedAtUtc
                        )
                        VALUES (
                            @gameId, @playerId, @playerName, @clanId, @isBot, @finalVp, @isWinner, @playedAt
                        );
                        """;
                    insPlayer.Parameters.AddWithValue("@gameId", record.GameId);
                    insPlayer.Parameters.AddWithValue("@playerId", player.PlayerId);
                    insPlayer.Parameters.AddWithValue("@playerName", player.Name);
                    insPlayer.Parameters.AddWithValue("@clanId", player.ClanId.ToString());
                    insPlayer.Parameters.AddWithValue("@isBot", player.IsBot ? 1 : 0);
                    insPlayer.Parameters.AddWithValue("@finalVp", player.FinalVp);
                    insPlayer.Parameters.AddWithValue("@isWinner", player.IsWinner ? 1 : 0);
                    insPlayer.Parameters.AddWithValue("@playedAt", createdIso);
                    insPlayer.ExecuteNonQuery();
                }
            }

            tx.Commit();
        }
    }

    public GameRecord? LoadGame(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return null;

        using SqliteConnection conn = OpenConnection();
        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT EnvelopeJson FROM Games WHERE GameId = @gameId;";
        cmd.Parameters.AddWithValue("@gameId", gameId);

        object? result = cmd.ExecuteScalar();
        if (result is null || result == DBNull.Value)
        {
            return null;
        }

        string envelopeJson = Convert.ToString(result, CultureInfo.InvariantCulture) ?? string.Empty;
        return _serializer.DeserializeRecord(envelopeJson);
    }

    public IReadOnlyList<ReplaySummary> ListGames(int limit = 50)
    {
        var results = new List<ReplaySummary>();
        using SqliteConnection conn = OpenConnection();
        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT GameId, Seed, ConfigName, ConfigVersion, CreatedAtUtc, IsFinished,
                   WinnerId, WinnerClan, DurationMinutes, ActionCount, PlayersSummaryJson
            FROM Games
            ORDER BY CreatedAtUtc DESC
            LIMIT @limit;
            """;
        cmd.Parameters.AddWithValue("@limit", Math.Max(1, limit));

        using SqliteDataReader reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string gameId = reader.GetString(0);
            int seed = reader.GetInt32(1);
            string configName = reader.GetString(2);
            string configVersion = reader.GetString(3);
            DateTimeOffset createdAt = DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture);
            bool isFinished = reader.GetInt32(5) == 1;
            string? winnerId = reader.IsDBNull(6) ? null : reader.GetString(6);
            ClanId? winnerClan = !reader.IsDBNull(7) && Enum.TryParse(reader.GetString(7), out ClanId parsedClan)
                ? parsedClan
                : null;
            double durationMinutes = reader.GetDouble(8);
            int actionCount = reader.GetInt32(9);
            string summaryJson = reader.GetString(10);

            IReadOnlyList<PlayerSummaryRecord> players;
            try
            {
                players = JsonSerializer.Deserialize<List<PlayerSummaryRecord>>(summaryJson, SummaryJsonOptions)
                    ?? throw new SaveCorruptedException($"PlayersSummaryJson for game '{gameId}' deserialized to null.");
            }
            catch (JsonException ex)
            {
                throw new SaveCorruptedException($"Corrupted PlayersSummaryJson for game '{gameId}': {ex.Message}", ex);
            }

            results.Add(new ReplaySummary(
                gameId,
                seed,
                configName,
                configVersion,
                createdAt,
                isFinished,
                winnerId,
                winnerClan,
                durationMinutes,
                actionCount,
                players));
        }

        return results;
    }

    public IReadOnlyList<HighScoreEntry> GetHighScores(int limit = 20)
    {
        var rawRows = new List<(string PlayerName, ClanId Clan, int FinalVp, bool IsWinner, DateTimeOffset PlayedAt)>();
        using SqliteConnection conn = OpenConnection();
        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT PlayerName, ClanId, FinalVp, IsWinner, PlayedAtUtc
            FROM PlayerMatchResults
            WHERE IsBot = 0;
            """;

        using SqliteDataReader reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string name = reader.GetString(0);
            if (!Enum.TryParse(reader.GetString(1), out ClanId clan))
            {
                throw new SaveCorruptedException($"Invalid ClanId stored in PlayerMatchResults for '{name}'.");
            }

            int vp = reader.GetInt32(2);
            bool isWinner = reader.GetInt32(3) == 1;
            DateTimeOffset playedAt = DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture);
            rawRows.Add((name, clan, vp, isWinner, playedAt));
        }

        return rawRows
            .GroupBy(r => r.PlayerName, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                int played = g.Count();
                int wins = g.Count(r => r.IsWinner);
                ClanId favorite = g.GroupBy(r => r.Clan).OrderByDescending(cg => cg.Count()).First().Key;
                return new HighScoreEntry(
                    PlayerName: g.First().PlayerName,
                    FavoriteClan: favorite,
                    GamesPlayed: played,
                    Wins: wins,
                    WinRatePercent: played > 0 ? Math.Round(wins * 100.0 / played, 1) : 0.0,
                    BestVp: g.Max(r => r.FinalVp),
                    AverageVp: Math.Round(g.Average(r => r.FinalVp), 2),
                    LastPlayedUtc: g.Max(r => r.PlayedAt));
            })
            .OrderByDescending(h => h.Wins)
            .ThenByDescending(h => h.WinRatePercent)
            .ThenByDescending(h => h.BestVp)
            .Take(Math.Max(1, limit))
            .ToArray();
    }

    public IReadOnlyList<ClanWinStat> GetClanStats()
    {
        var byClan = new Dictionary<ClanId, (int Played, int Wins, double AvgVp)>();

        using SqliteConnection conn = OpenConnection();
        using SqliteCommand cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT ClanId, COUNT(*) AS Played, SUM(IsWinner) AS Wins, AVG(FinalVp) AS AvgVp
            FROM PlayerMatchResults
            GROUP BY ClanId;
            """;

        using SqliteDataReader reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            if (!Enum.TryParse(reader.GetString(0), out ClanId clan))
            {
                throw new SaveCorruptedException($"Invalid ClanId '{reader.GetString(0)}' in PlayerMatchResults.");
            }

            int played = reader.GetInt32(1);
            int wins = reader.IsDBNull(2) ? 0 : reader.GetInt32(2);
            double avgVp = reader.IsDBNull(3) ? 0.0 : reader.GetDouble(3);
            byClan[clan] = (played, wins, avgVp);
        }

        var results = new List<ClanWinStat>();
        foreach (ClanId clan in Enum.GetValues<ClanId>())
        {
            if (byClan.TryGetValue(clan, out var agg) && agg.Played > 0)
            {
                results.Add(new ClanWinStat(
                    ClanId: clan,
                    GamesPlayed: agg.Played,
                    Wins: agg.Wins,
                    WinRatePercent: Math.Round(agg.Wins * 100.0 / agg.Played, 1),
                    AverageVp: Math.Round(agg.AvgVp, 2)));
            }
            else
            {
                results.Add(new ClanWinStat(clan, 0, 0, 0.0, 0.0));
            }
        }

        return results;
    }

    public bool DeleteGame(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return false;

        lock (_writeLock)
        {
            using SqliteConnection conn = OpenConnection();
            using SqliteTransaction tx = conn.BeginTransaction();

            using (SqliteCommand delPlayers = conn.CreateCommand())
            {
                delPlayers.Transaction = tx;
                delPlayers.CommandText = "DELETE FROM PlayerMatchResults WHERE GameId = @gameId;";
                delPlayers.Parameters.AddWithValue("@gameId", gameId);
                delPlayers.ExecuteNonQuery();
            }

            int deleted;
            using (SqliteCommand delGame = conn.CreateCommand())
            {
                delGame.Transaction = tx;
                delGame.CommandText = "DELETE FROM Games WHERE GameId = @gameId;";
                delGame.Parameters.AddWithValue("@gameId", gameId);
                deleted = delGame.ExecuteNonQuery();
            }

            tx.Commit();
            return deleted > 0;
        }
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using SqliteCommand pragmaCmd = conn.CreateCommand();
        pragmaCmd.CommandText = "PRAGMA busy_timeout = 5000;";
        pragmaCmd.ExecuteNonQuery();
        return conn;
    }

    private void EnsureSchema()
    {
        lock (_writeLock)
        {
            using SqliteConnection conn = OpenConnection();
            if (!_isInMemory)
            {
                using SqliteCommand walCmd = conn.CreateCommand();
                walCmd.CommandText = "PRAGMA journal_mode = WAL;";
                walCmd.ExecuteNonQuery();
            }

            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS Games (
                    GameId TEXT PRIMARY KEY,
                    Seed INTEGER NOT NULL,
                    ConfigName TEXT NOT NULL,
                    ConfigVersion TEXT NOT NULL,
                    CreatedAtUtc TEXT NOT NULL,
                    UpdatedAtUtc TEXT NOT NULL,
                    IsFinished INTEGER NOT NULL,
                    WinnerId TEXT NULL,
                    WinnerClan TEXT NULL,
                    DurationMinutes REAL NOT NULL,
                    ActionCount INTEGER NOT NULL,
                    PlayersSummaryJson TEXT NOT NULL,
                    EnvelopeJson TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS PlayerMatchResults (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    GameId TEXT NOT NULL,
                    PlayerId TEXT NOT NULL,
                    PlayerName TEXT NOT NULL,
                    ClanId TEXT NOT NULL,
                    IsBot INTEGER NOT NULL,
                    FinalVp INTEGER NOT NULL,
                    IsWinner INTEGER NOT NULL,
                    PlayedAtUtc TEXT NOT NULL,
                    FOREIGN KEY (GameId) REFERENCES Games(GameId) ON DELETE CASCADE
                );

                CREATE INDEX IF NOT EXISTS IX_PlayerMatchResults_GameId ON PlayerMatchResults(GameId);
                CREATE INDEX IF NOT EXISTS IX_PlayerMatchResults_ClanId ON PlayerMatchResults(ClanId);
                """;
            cmd.ExecuteNonQuery();
        }
    }
}
