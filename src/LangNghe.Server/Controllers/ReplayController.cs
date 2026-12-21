using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;
using LangNghe.Infrastructure.Persistence;
using LangNghe.Server.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace LangNghe.Server.Controllers;

[ApiController]
[Route("api/replays")]
public sealed class ReplayController : ControllerBase
{
    private readonly IGameRepository _repository;
    private readonly GameSaveSerializer _serializer;
    private readonly GameConfig _defaultConfig;
    private readonly GameSetup _setup;
    private readonly GameEngine _engine;
    private readonly ViewBuilder _viewBuilder;

    public ReplayController(
        IGameRepository repository,
        GameSaveSerializer serializer,
        GameConfig defaultConfig,
        GameSetup setup,
        GameEngine engine,
        ViewBuilder viewBuilder)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _defaultConfig = defaultConfig ?? throw new ArgumentNullException(nameof(defaultConfig));
        _setup = setup ?? throw new ArgumentNullException(nameof(setup));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _viewBuilder = viewBuilder ?? throw new ArgumentNullException(nameof(viewBuilder));
    }

    [HttpGet]
    public ActionResult<IReadOnlyList<ReplaySummaryDto>> ListReplays([FromQuery] int limit = 30)
    {
        int clampedLimit = Math.Clamp(limit, 1, 100);
        IReadOnlyList<ReplaySummary> summaries = _repository.ListGames(clampedLimit);

        var result = summaries
            .Select(MapSummary)
            .ToArray();

        return Ok(result);
    }

    [HttpGet("{gameId}")]
    public ActionResult<ReplayDetailDto> GetReplay(string gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return BadRequest(new ServerErrorDto("InvalidAction", "gameId is required."));
        }

        GameRecord? record = _repository.LoadGame(gameId);
        if (record is null)
        {
            return NotFound(new ServerErrorDto("NotFound", $"Replay '{gameId}' was not found."));
        }

        ReplayDetailDto detail = BuildReplayDetail(record);
        return Ok(detail);
    }

    private static ReplaySummaryDto MapSummary(ReplaySummary summary)
    {
        PlayerSummaryRecord? winner = summary.PlayersSummary.FirstOrDefault(p => p.IsWinner);

        string roomCode = summary.GameId.Contains('-')
            ? summary.GameId.Split('-')[0]
            : summary.GameId;

        return new ReplaySummaryDto(
            GameId: summary.GameId,
            RoomCode: roomCode,
            PlayedAt: summary.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
            WinnerName: winner?.Name ?? "Chưa kết thúc",
            WinnerClan: summary.WinnerClan ?? winner?.ClanId ?? ClanId.LyTruong,
            TotalTurns: Math.Max(1, summary.ActionCount / 3),
            TotalRounds: Math.Max(1, summary.ActionCount / 12),
            PlayerCount: summary.PlayersSummary.Count,
            Seed: summary.Seed);
    }

    private ReplayDetailDto BuildReplayDetail(GameRecord record)
    {
        PlayerSummaryRecord? winner = record.PlayersSummary.FirstOrDefault(p => p.IsWinner);

        string roomCode = record.GameId.Contains('-')
            ? record.GameId.Split('-')[0]
            : record.GameId;

        var setupInfos = record.PlayersSummary
            .Select(p => new PlayerSetupInfo(p.PlayerId, p.Name, p.ClanId, p.Color, p.IsBot))
            .ToArray();

        GameConfig replayConfig = ResolveReplayConfig(record);
        GameState replayState = _setup.CreateNewGame(record.GameId, record.Seed, replayConfig, setupInfos);
        PlayerView initialCoreView = _viewBuilder.BuildForPlayer(replayState, replayState.Players[0].Id);
        PlayerViewDto initialView = PlayerViewMapper.ToDto(
            initialCoreView,
            new RoomProjectionContext(
                RoomCode: roomCode,
                RoomName: $"Replay {record.GameId}",
                PhaseSecondsRemaining: 0,
                PhaseSecondsTotal: 0,
                ChoPhienFreeTradeSeconds: 0,
                BotSpeed: 1,
                BotDifficulties: new Dictionary<string, string>(),
                Logs: []));

        var steps = new List<ReplayStepDto>(record.ActionLog.Count);
        int maxRound = 1;
        int maxTurn = 1;

        for (int i = 0; i < record.ActionLog.Count; i++)
        {
            SerializedActionEntry entry = record.ActionLog[i];
            GameAction action = _serializer.DeserializeAction(entry);
            LangNghe.Core.Messages.ActionResult res = _engine.TryApply(replayState, action);

            maxRound = Math.Max(maxRound, replayState.TurnState.Round);
            maxTurn = Math.Max(maxTurn, replayState.TurnState.TurnNumber);

            Player? actor = replayState.Players.FirstOrDefault(p => p.Id == action.PlayerId);
            int[]? dice = replayState.TurnState.LastDice.HasValue && action is RollDiceAction
                ? [replayState.TurnState.LastDice.Value.Die1, replayState.TurnState.LastDice.Value.Die2]
                : null;

            var vpSnapshot = replayState.Players.ToDictionary(
                p => p.Id,
                p => _engine.Scoring.CalculateVp(replayState, p).TotalVp,
                StringComparer.Ordinal);

            string summaryText = res.Events.Count > 0
                ? string.Join(" · ", res.Events
                    .Take(2)
                    .Select(ev => GameEventMapper.ToDto(ev, replayState, entry.TimestampUtc).Message))
                : $"{actor?.Name ?? action.PlayerId}: {entry.ActionType}";

            string? highlightHexId = res.Events
                .Select(ev => ev.PublicPayload.GetValueOrDefault("tileId"))
                .FirstOrDefault(tid => !string.IsNullOrWhiteSpace(tid));

            var buildings = replayState.Board.Buildings.Values
                .OrderBy(b => b.VertexId, StringComparer.Ordinal)
                .Select(b => new VertexBuildingDto(
                    b.VertexId,
                    b.OwnerId,
                    b.BuildingKind,
                    b.Benefit,
                    b.HasXuongNghe,
                    b.XuongNgheUsedThisTurn))
                .ToArray();

            var edges = replayState.Board.PathPieces.Values
                .OrderBy(e => e.EdgeId, StringComparer.Ordinal)
                .Select(e => new EdgePieceDto(e.EdgeId, e.OwnerId, e.PieceKind))
                .ToArray();

            var dikeOwners = new Dictionary<string, string>(replayState.Board.DikeOwners, StringComparer.Ordinal);

            steps.Add(new ReplayStepDto(
                StepIndex: i + 1,
                Turn: replayState.TurnState.TurnNumber,
                Round: replayState.TurnState.Round,
                Phase: replayState.TurnState.Phase,
                ActorName: actor?.Name ?? action.PlayerId,
                ActorColor: actor?.Color ?? "#B8332A",
                ActionType: entry.ActionType,
                EventSummary: summaryText,
                Dice: dice,
                VpSnapshot: vpSnapshot,
                HighlightHexId: highlightHexId,
                Buildings: buildings,
                Edges: edges,
                NuocLonTileId: replayState.Board.NuocLonTileId,
                DikeOwners: dikeOwners));
        }

        var summary = new ReplaySummaryDto(
            GameId: record.GameId,
            RoomCode: roomCode,
            PlayedAt: record.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
            WinnerName: winner?.Name ?? "Chưa kết thúc",
            WinnerClan: record.WinnerClan ?? winner?.ClanId ?? ClanId.LyTruong,
            TotalTurns: maxTurn,
            TotalRounds: maxRound,
            PlayerCount: record.PlayersSummary.Count,
            Seed: record.Seed);

        return new ReplayDetailDto(summary, initialView, steps);
    }

    private GameConfig ResolveReplayConfig(GameRecord record)
    {
        if (string.IsNullOrWhiteSpace(record.SnapshotJson))
        {
            return _defaultConfig;
        }

        try
        {
            return _serializer.DeserializeGameState(record.SnapshotJson).Config;
        }
        catch (LangNghe.Core.Common.Exceptions.SaveCorruptedException)
        {
            return _defaultConfig;
        }
    }
}
