using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine.Handlers;
using LangNghe.Core.Events;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine;

/// <summary>
/// Central State Machine Facade: validates and applies GameAction in-place on GameState,
/// evaluates HoiLang awards/steals, checks Victory conditions, publishes domain events to IGameEventBus,
/// and returns ActionResult(Events).
/// </summary>
public sealed class GameEngine
{
    private readonly Dictionary<Type, IActionHandler> _handlersByActionType;
    private readonly ScoringService _scoringService;
    private readonly IGameEventBus? _eventBus;

    public GameEngine(IGameEventBus? eventBus = null)
        : this(CreateDefaultHandlers(), new ScoringService(), eventBus)
    {
    }

    public GameEngine(
        IEnumerable<IActionHandler> handlers,
        ScoringService? scoringService = null,
        IGameEventBus? eventBus = null)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        _scoringService = scoringService ?? new ScoringService();
        _eventBus = eventBus;
        _handlersByActionType = new Dictionary<Type, IActionHandler>();

        foreach (IActionHandler handler in handlers)
        {
            foreach (Type actionType in handler.SupportedActionTypes)
            {
                _handlersByActionType[actionType] = handler;
            }
        }
    }

    public static IReadOnlyList<IActionHandler> CreateDefaultHandlers() =>
    [
        new DiceRollHandler(),
        new NuocLonHandler(),
        new MarketAndTradeHandler(),
        new BuildHandler(),
        new CardPlayHandler(),
        new ChoPhienHandler(),
        new TimeoutAndAbandonHandler()
    ];

    public ScoringService Scoring => _scoringService;
    public IGameEventBus? EventBus => _eventBus;

    public ActionResult Apply(GameState state, GameAction action)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(action);

        if (state.TurnState.Phase == TurnPhase.Finished)
        {
            throw new InvalidMoveException(ErrorCode.GameAlreadyFinished,
                $"Game {state.GameId} has already finished (Winner: {state.WinnerId}).");
        }

        if (!_handlersByActionType.TryGetValue(action.GetType(), out IActionHandler? handler))
        {
            throw new InvalidMoveException(ErrorCode.InvalidAction,
                $"No IActionHandler registered for action type {action.GetType().Name}.");
        }

        var events = new List<GameEvent>();
        events.AddRange(handler.Handle(state, action));

        if (state.TurnState.Phase != TurnPhase.Finished)
        {
            events.AddRange(_scoringService.EvaluateHoiLangs(state));
            events.AddRange(_scoringService.CheckVictory(state));
        }

        _eventBus?.PublishMany(events);

        return new ActionResult(Succeeded: true, Events: events);
    }

    /// <summary>
    /// Safe wrapper returning a failed ActionResult on InvalidMoveException without swallowing unexpected errors.
    /// </summary>
    public ActionResult TryApply(GameState state, GameAction action)
    {
        try
        {
            return Apply(state, action);
        }
        catch (InvalidMoveException ex)
        {
            return new ActionResult(
                Succeeded: false,
                Events: [],
                ErrorCode: ex.ErrorCode,
                ErrorMessage: ex.Message);
        }
    }
}
