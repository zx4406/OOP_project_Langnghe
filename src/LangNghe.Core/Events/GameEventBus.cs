using LangNghe.Core.Messages;

namespace LangNghe.Core.Events;

/// <summary>
/// Thread-safe, detach-safe in-memory Observer bus for Core domain events.
/// Snapshots subscribers prior to dispatch and re-checks active membership so unsubscribing
/// inside OnGameEvent never throws InvalidOperationException or NullReferenceException.
/// </summary>
public sealed class GameEventBus : IGameEventBus
{
    private readonly object _syncRoot = new();
    private readonly List<IGameEventObserver> _observers = [];

    public int ObserverCount
    {
        get
        {
            lock (_syncRoot)
            {
                return _observers.Count;
            }
        }
    }

    public void Subscribe(IGameEventObserver observer)
    {
        ArgumentNullException.ThrowIfNull(observer);

        lock (_syncRoot)
        {
            if (!_observers.Contains(observer))
            {
                _observers.Add(observer);
            }
        }
    }

    public void Unsubscribe(IGameEventObserver observer)
    {
        if (observer is null)
        {
            return;
        }

        lock (_syncRoot)
        {
            _observers.Remove(observer);
        }
    }

    public void Publish(GameEvent gameEvent)
    {
        ArgumentNullException.ThrowIfNull(gameEvent);

        IGameEventObserver[] snapshot;
        lock (_syncRoot)
        {
            if (_observers.Count == 0)
            {
                return;
            }

            snapshot = _observers.ToArray();
        }

        foreach (IGameEventObserver observer in snapshot)
        {
            bool stillSubscribed;
            lock (_syncRoot)
            {
                stillSubscribed = _observers.Contains(observer);
            }

            if (stillSubscribed)
            {
                observer.OnGameEvent(gameEvent);
            }
        }
    }

    public void PublishMany(IReadOnlyList<GameEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);

        for (int i = 0; i < events.Count; i++)
        {
            Publish(events[i]);
        }
    }

    public void Clear()
    {
        lock (_syncRoot)
        {
            _observers.Clear();
        }
    }
}
