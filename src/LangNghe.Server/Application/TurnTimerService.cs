using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Messages;

namespace LangNghe.Server.Application;

/// <summary>
/// Server-authoritative real-time turn phase clock (GDD Section 13.3 &amp; 16.3).
/// Tracks per-room countdowns (default 60s Trade / 90s Build / 30s Discard)
/// and is the ONLY component that synthesizes and dispatches TimeoutAction.
/// </summary>
public sealed class TurnTimerService : BackgroundService
{
    private readonly RoomManager _roomManager;
    private readonly ILogger<TurnTimerService> _logger;
    private readonly TimeSpan _pollInterval;

    public TurnTimerService(
        RoomManager roomManager,
        ILogger<TurnTimerService> logger,
        TimeSpan? pollInterval = null)
    {
        _roomManager = roomManager ?? throw new ArgumentNullException(nameof(roomManager));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _pollInterval = pollInterval ?? TimeSpan.FromSeconds(1);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_pollInterval);
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            await ProcessExpiredTimersAsync(DateTimeOffset.UtcNow, stoppingToken);
        }
    }

    public async Task<int> ProcessExpiredTimersAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<PendingPhaseTimeout> expired = _roomManager.GetExpiredPhaseTimeouts(nowUtc);
        int dispatched = 0;

        foreach (PendingPhaseTimeout item in expired)
        {
            try
            {
                var timeoutAction = new TimeoutAction(item.TargetPlayerId, item.ExpectedPhase);
                ActionDispatchResult result = await _roomManager.SubmitSystemActionAsync(
                    item.RoomCode,
                    timeoutAction,
                    cancellationToken);

                if (result.Succeeded)
                {
                    dispatched++;
                }
            }
            catch (InvalidMoveException ex)
            {
                _logger.LogDebug(ex,
                    "Skipped stale timeout for room {RoomCode} phase {Phase}.",
                    item.RoomCode,
                    item.ExpectedPhase);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex,
                    "Unexpected error while processing timeout for room {RoomCode} phase {Phase}.",
                    item.RoomCode,
                    item.ExpectedPhase);
            }
        }

        return dispatched;
    }
}
