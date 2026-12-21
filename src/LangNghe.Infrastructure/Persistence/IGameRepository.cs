namespace LangNghe.Infrastructure.Persistence;

/// <summary>
/// Persistence abstraction for saved matches, replays, HighScore leaderboard, and Clan win-rate statistics.
/// </summary>
public interface IGameRepository
{
    void SaveGame(GameRecord record);
    GameRecord? LoadGame(string gameId);
    IReadOnlyList<ReplaySummary> ListGames(int limit = 50);
    IReadOnlyList<HighScoreEntry> GetHighScores(int limit = 20);
    IReadOnlyList<ClanWinStat> GetClanStats();
    bool DeleteGame(string gameId);
}
