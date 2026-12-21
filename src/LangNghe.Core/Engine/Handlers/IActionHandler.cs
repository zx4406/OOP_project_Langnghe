using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine.Handlers;

public interface IActionHandler
{
    IReadOnlyCollection<Type> SupportedActionTypes { get; }
    IReadOnlyList<GameEvent> Handle(GameState state, GameAction action);
}
