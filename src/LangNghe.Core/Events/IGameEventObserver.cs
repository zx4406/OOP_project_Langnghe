using LangNghe.Core.Messages;

namespace LangNghe.Core.Events;

/// <summary>
/// Observer contract for receiving domain GameEvents published by GameEngine (MI-4.6 / MI-5.2).
/// Pure Core interface with zero I/O, UI, or persistence dependencies.
/// </summary>
public interface IGameEventObserver
{
    void OnGameEvent(GameEvent gameEvent);
}
