using LangNghe.AI;
using LangNghe.AI.Personalities;
using LangNghe.Core.Algorithms;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;
using LangNghe.Infrastructure.Config;

namespace LangNghe.Simulation;

/// <summary>
/// Composition Root for headless multi-bot balance simulation (GDD Section 14.5 &amp; 16.4).
/// Wires HuongUocFactory, BotFactory, JsonConfigLoader, GameSetup, GameEngine, and BalanceReporter.
/// Usage:
///   dotnet run --project src/LangNghe.Simulation -- --games 20 --seed 4090 --config config/default-rules.v1.json --out report.csv --mode balanced|hard-vs-easy
/// </summary>
public static class Program
{
    private static readonly string[] PlayerColors = ["#B8332A", "#2C5E8A", "#2E7D32", "#B8860B"];
    private static readonly ClanId[] AllClans =
    [
        ClanId.LyTruong,
        ClanId.ThuongLai,
        ClanId.ThoCa,
        ClanId.ChaiLuoi,
        ClanId.TamTang
    ];

    public static int Main(string[] args)
    {
        SimulationOptions options = ParseArgs(args);

        // Composition Root wiring
        var configLoader = new JsonConfigLoader();
        GameConfig config = string.IsNullOrWhiteSpace(options.ConfigPath)
            ? configLoader.LoadDefault()
            : configLoader.LoadFromFile(options.ConfigPath);

        HuongUocFactory huongUocFactory = HuongUocFactory.CreateDefault();
        BotFactory botFactory = BotFactory.CreateDefault();
        var gameSetup = new GameSetup(huongUocFactory, new RiverGenerator(), BoardTopology.Standard);
        var engine = new GameEngine();
        var viewBuilder = new ViewBuilder();
        var reporter = new BalanceReporter();

        Console.WriteLine($"Lang Nghe Headless Simulation | Config: {config.ConfigName} v{config.ConfigVersion} | Games: {options.Games} | Seed: {options.Seed} | Mode: {options.Mode}");

        for (int gameIdx = 0; gameIdx < options.Games; gameIdx++)
        {
            int gameSeed = unchecked(options.Seed + gameIdx * 7919);
            GameSimulationResult result = RunSingleMatch(
                gameIdx + 1,
                gameSeed,
                config,
                options,
                gameSetup,
                engine,
                viewBuilder,
                botFactory);
            reporter.AddResult(result);
        }

        Console.WriteLine(reporter.FormatConsoleReport());

        if (!string.IsNullOrWhiteSpace(options.OutCsvPath))
        {
            reporter.ExportCsv(options.OutCsvPath);
            Console.WriteLine($"CSV report written to: {options.OutCsvPath}");
        }

        return 0;
    }

    private static GameSimulationResult RunSingleMatch(
        int gameIndex,
        int gameSeed,
        GameConfig config,
        SimulationOptions options,
        GameSetup gameSetup,
        GameEngine engine,
        ViewBuilder viewBuilder,
        BotFactory botFactory)
    {
        var seatInfos = new List<PlayerSetupInfo>(4);
        var botsByPlayerId = new Dictionary<string, IBotPlayer>(StringComparer.Ordinal);
        var difficultyByPlayerId = new Dictionary<string, string>(StringComparer.Ordinal);

        for (int seat = 0; seat < 4; seat++)
        {
            ClanId clan = AllClans[(gameIndex + seat) % AllClans.Length];
            BotPersonality personality = BotPersonality.ForClan(clan);
            string difficulty = ResolveSeatDifficulty(options, gameIndex, seat);
            string playerId = $"P{seat + 1}";

            seatInfos.Add(new PlayerSetupInfo(
                Id: playerId,
                Name: $"{personality.DisplayName} ({difficulty})",
                ClanId: clan,
                Color: PlayerColors[seat],
                IsBot: true));

            botsByPlayerId[playerId] = botFactory.Create(difficulty, personality);
            difficultyByPlayerId[playerId] = difficulty;
        }

        GameState state = gameSetup.CreateNewGame($"SIM_{gameIndex}_{gameSeed}", gameSeed, config, seatInfos);
        IRng botRng = new DeterministicRng(unchecked(gameSeed * 31 + 17));

        int actionCount = 0;
        int maxActions = options.MaxTurns * 28;

        while (state.TurnState.Phase != TurnPhase.Finished &&
               state.TurnState.TurnNumber <= options.MaxTurns &&
               actionCount < maxActions)
        {
            string actorId = SelectNextActor(state);
            PlayerView view = viewBuilder.BuildForPlayer(state, actorId);

            if (view.LegalActions.Count == 0)
            {
                break;
            }

            IBotPlayer bot = botsByPlayerId[actorId];
            GameAction chosen = bot.ChooseAction(view, botRng);
            ActionResult res = engine.Apply(state, chosen);
            if (!res.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Bot {actorId} ({bot.DifficultyKey}) produced illegal action {chosen.GetType().Name}: {res.ErrorCode} {res.ErrorMessage}");
            }

            actionCount++;
        }

        bool completedNormally = state.TurnState.Phase == TurnPhase.Finished && state.WinnerId is not null;
        Player? winner = state.WinnerId is not null ? state.GetPlayer(state.WinnerId) : null;
        string? winnerDiff = winner is not null ? difficultyByPlayerId[winner.Id] : null;

        var outcomes = state.Players
            .Select(p => new PlayerSimulationOutcome(
                p.Id,
                p.Clan.Id,
                difficultyByPlayerId[p.Id],
                engine.Scoring.CalculateVp(state, p).TotalVp,
                IsWinner: p.Id == state.WinnerId))
            .ToArray();

        return new GameSimulationResult(
            GameIndex: gameIndex,
            Seed: gameSeed,
            CompletedNormally: completedNormally,
            WinnerId: state.WinnerId,
            WinnerClan: winner?.Clan.Id,
            WinnerDifficulty: winnerDiff,
            TotalTurns: state.TurnState.TurnNumber,
            TotalRounds: state.TurnState.Round,
            TotalActions: actionCount,
            EstimatedDurationMinutes: Math.Round(state.TurnState.TurnNumber * BalanceReporter.EstimatedMinutesPerTurn, 2),
            Players: outcomes);
    }

    private static string ResolveSeatDifficulty(SimulationOptions options, int gameIndex, int seat)
    {
        if (string.Equals(options.Mode, "hard-vs-easy", StringComparison.OrdinalIgnoreCase))
        {
            // Rotate seats fairly: 2 Hard vs 2 Easy
            return ((seat + gameIndex) % 2 == 0) ? "Hard" : "Easy";
        }

        return options.Difficulty;
    }

    private static string SelectNextActor(GameState state)
    {
        bool isConcurrentPhase = state.TurnState.Phase is
            TurnPhase.RollFirstPlayer or TurnPhase.NuocLonDiscard or TurnPhase.ChoPhienFreeTrade;

        if (isConcurrentPhase && state.TurnState.PendingPlayers.Count > 0)
        {
            foreach (Player p in state.Players)
            {
                if (state.TurnState.PendingPlayers.Contains(p.Id))
                {
                    return p.Id;
                }
            }
        }

        // Resolve targeted pending P2P trade offers before returning control to active player
        if (state.TurnState.Phase == TurnPhase.Trade)
        {
            TradeOffer? pendingTargeted = state.TradeOffers.FirstOrDefault(o =>
                o.Status == TradeOfferStatus.Pending && !string.IsNullOrWhiteSpace(o.ToPlayerId));
            if (pendingTargeted is not null && !string.IsNullOrWhiteSpace(pendingTargeted.ToPlayerId))
            {
                return pendingTargeted.ToPlayerId;
            }
        }

        return state.GetCurrentPlayer().Id;
    }

    private static SimulationOptions ParseArgs(string[] args)
    {
        int games = 20;
        int seed = 4090;
        string? configPath = null;
        string? outCsvPath = null;
        string mode = "balanced";
        string difficulty = "Normal";
        int maxTurns = 180;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg.Equals("--games", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[i + 1], out int g))
            {
                games = Math.Max(1, g);
                i++;
            }
            else if (arg.Equals("--seed", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[i + 1], out int s))
            {
                seed = s;
                i++;
            }
            else if (arg.Equals("--config", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                configPath = args[++i];
            }
            else if (arg.Equals("--out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                outCsvPath = args[++i];
            }
            else if (arg.Equals("--mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                mode = args[++i];
            }
            else if (arg.Equals("--difficulty", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                difficulty = args[++i];
            }
            else if (arg.Equals("--max-turns", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[i + 1], out int mt))
            {
                maxTurns = Math.Max(20, mt);
                i++;
            }
        }

        return new SimulationOptions(games, seed, configPath, outCsvPath, mode, difficulty, maxTurns);
    }

    private sealed record SimulationOptions(
        int Games,
        int Seed,
        string? ConfigPath,
        string? OutCsvPath,
        string Mode,
        string Difficulty,
        int MaxTurns);
}
