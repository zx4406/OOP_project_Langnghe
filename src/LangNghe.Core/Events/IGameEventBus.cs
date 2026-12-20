using LangNghe.Core.Messages;

namespace LangNghe.Core.Events;

/// <summary>
/// Subject / EventBus abstraction for decoupling GameEngine event producers from telemetry,
/// logging, audio, and custom OCP observers (MI-4.6 / MI-5.2).
/// </summary>
public interface IGameEventBus
{
    int ObserverCount { get; }
    void Subscribe(IGameEventObserver observer);
    void Unsubscribe(IGameEventObserver observer);
    void Publish(GameEvent gameEvent);
    void PublishMany(IReadOnlyList<GameEvent> events);
    void Clear();
}
