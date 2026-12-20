using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Server.Application;

/// <summary>
/// Asynchronous background coordinator for Bot AI turns (GDD Section 14.4).
/// Respects the per-room speed multiplier (1x / 2x / 4x) and dispatches bot decisions
/// built strictly from PlayerView.
/// </summary>
public sealed class BotRunnerService : BackgroundService
{
    private readonly RoomManager _roomManager;
    private readonly ILogger<BotRunnerService> _logger;
    private readonly TimeSpan _pollInterval;

    public BotRunnerService(
        RoomManager roomManager,
        ILogger<BotRunnerService> logger,
        TimeSpan? pollInterval = null)
    {
        _roomManager = roomManager ?? throw new ArgumentNullException(nameof(roomManager));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _pollInterval = pollInterval ?? TimeSpan.FromMilliseconds(250);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_pollInterval);
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            await StepBotsOnceAsync(DateTimeOffset.UtcNow, stoppingToken);
        }
    }

    public async Task<int> StepBotsOnceAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<PendingBotTurn> readyBots = _roomManager.GetReadyBotTurns(nowUtc);
        int executed = 0;

        foreach (PendingBotTurn turn in readyBots)
        {
            try
            {
                bool applied = await _roomManager.ExecuteBotStepAsync(turn.RoomCode, turn.BotPlayerId, cancellationToken);
                if (applied)
                {
                    executed++;
                }
            }
            catch (InvalidMoveException ex)
            {
                _logger.LogWarning(ex,
                    "Bot {BotPlayerId} in room {RoomCode} produced a rejected move.",
                    turn.BotPlayerId,
                    turn.RoomCode);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex,
                    "Unexpected error running bot {BotPlayerId} in room {RoomCode}.",
                    turn.BotPlayerId,
                    turn.RoomCode);
            }
        }

        return executed;
    }
}
