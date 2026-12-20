using System.Collections.Concurrent;
using LangNghe.Core.Common;
using LangNghe.Core.Events;
using LangNghe.Core.Messages;
using LangNghe.Server.Dtos;

namespace LangNghe.Server.Application;

/// <summary>
/// Live Observer subscribed to IGameEventBus at the Server Composition Root (Program.cs).
/// Collects real-time match telemetry (dice rolls, builds, trades, victories) without coupling GameEngine to Server I/O.
/// </summary>
public sealed class MatchTelemetryObserver : IGameEventObserver
{
    private long _totalEventsObserved;
    private long _diceRollsObserved;
    private long _buildsObserved;
    private long _tradesObserved;
    private long _victoriesObserved;
    private readonly ConcurrentDictionary<EventCode, long> _countsByCode = new();

    public long TotalEventsObserved => Interlocked.Read(ref _totalEventsObserved);
    public long DiceRollsObserved => Interlocked.Read(ref _diceRollsObserved);
    public long BuildsObserved => Interlocked.Read(ref _buildsObserved);
    public long TradesObserved => Interlocked.Read(ref _tradesObserved);
    public long VictoriesObserved => Interlocked.Read(ref _victoriesObserved);

    public void OnGameEvent(GameEvent gameEvent)
    {
        if (gameEvent is null)
        {
            return;
        }

        Interlocked.Increment(ref _totalEventsObserved);
        _countsByCode.AddOrUpdate(gameEvent.Code, 1, (_, current) => current + 1);

        switch (gameEvent.Code)
        {
            case EventCode.DiceRolled:
            case EventCode.FirstPlayerRolled:
                Interlocked.Increment(ref _diceRollsObserved);
                break;

            case EventCode.RoadBuilt:
            case EventCode.BoatBuilt:
            case EventCode.NhaBuilt:
            case EventCode.DinhUpgraded:
            case EventCode.XuongNgheAttached:
            case EventCode.DikeBuilt:
            case EventCode.GoodsCrafted:
                Interlocked.Increment(ref _buildsObserved);
                break;

            case EventCode.TradeAccepted:
            case EventCode.BankTraded:
            case EventCode.LuxuryTraded:
            case EventCode.ChoPhienMarketTraded:
                Interlocked.Increment(ref _tradesObserved);
                break;

            case EventCode.GameWon:
                Interlocked.Increment(ref _victoriesObserved);
                break;
        }
    }

    public LiveTelemetryDto GetSnapshot() => new(
        TotalEventsObserved: TotalEventsObserved,
        DiceRollsObserved: DiceRollsObserved,
        BuildsObserved: BuildsObserved,
        TradesObserved: TradesObserved,
        VictoriesObserved: VictoriesObserved);

    public IReadOnlyDictionary<EventCode, long> GetCountsByEventCode() =>
        new Dictionary<EventCode, long>(_countsByCode);
}
