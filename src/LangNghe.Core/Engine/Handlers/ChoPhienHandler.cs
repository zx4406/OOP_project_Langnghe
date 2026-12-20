using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine.Handlers;

/// <summary>
/// Handles ChoPhien (village market fair every 4 rounds):
/// 2:1 market trades (max 2 per player, ThuongLai +1) and 2-minute free P2P trading phase.
/// </summary>
public sealed class ChoPhienHandler : IActionHandler
{
    private readonly Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>> _dispatch;

    public ChoPhienHandler()
    {
        _dispatch = new Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>>
        {
            [typeof(ChoPhienMarketTradeAction)] = (s, a) => HandleMarketTrade(s, (ChoPhienMarketTradeAction)a),
            [typeof(EndChoPhienFreeTradeAction)] = (s, a) => HandleEndFreeTrade(s, (EndChoPhienFreeTradeAction)a)
        };
    }

    public IReadOnlyCollection<Type> SupportedActionTypes => _dispatch.Keys;

    public IReadOnlyList<GameEvent> Handle(GameState state, GameAction action) =>
        _dispatch[action.GetType()](state, action);

    public static int GetMaxMarketTrades(GameState state, Player player) =>
        state.Config.ChoPhienMarketTradesPerPlayer + player.Clan.GetExtraChoPhienMarketTrades();

    private static IReadOnlyList<GameEvent> HandleMarketTrade(GameState state, ChoPhienMarketTradeAction action)
    {
        if (state.TurnState.Phase != TurnPhase.ChoPhienMarket)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "ChoPhienMarketTrade is only valid during ChoPhienMarket phase.");

        Player current = state.GetCurrentPlayer();
        if (current.Id != action.PlayerId)
            throw new InvalidMoveException(ErrorCode.NotYourTurn, $"It is {current.Id}'s turn in ChoPhienMarket.");

        if (current.IsAbandoned || current.Presence == PlayerPresence.TemporarilyAway)
            throw new InvalidMoveException(ErrorCode.InvalidTrade, "Away or abandoned players cannot participate in ChoPhien.");

        int maxTrades = GetMaxMarketTrades(state, current);
        if (current.ChoPhienMarketTradesUsed >= maxTrades)
        {
            throw new InvalidMoveException(ErrorCode.ChoPhienLimitReached,
                $"Player {current.Id} has already used all {maxTrades} ChoPhien market trades.");
        }

        if (action.GiveResource == action.ReceiveResource)
            throw new InvalidMoveException(ErrorCode.InvalidTrade, "GiveResource and ReceiveResource must differ.");

        int ratio = state.Config.ChoPhienMarketRatio;
        if (current.Hand.GetRaw(action.GiveResource) < ratio)
        {
            throw new InvalidMoveException(ErrorCode.InsufficientResources,
                $"Need {ratio} {action.GiveResource} for ChoPhien 2:1 market trade.");
        }

        if (!state.Bank.HasEnoughRaw(action.ReceiveResource, 1))
        {
            throw new InvalidMoveException(ErrorCode.InsufficientBankSupply,
                $"Bank does not have {action.ReceiveResource}.");
        }

        current.PayRaw(action.GiveResource, ratio, state.Bank);
        current.ReceiveRaw(action.ReceiveResource, 1, state.Bank);
        current.RecordChoPhienMarketTrade();

        return
        [
            state.CreateEvent(
                EventCode.ChoPhienMarketTraded,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["give"] = action.GiveResource.ToString(),
                    ["giveAmount"] = ratio.ToString(),
                    ["receive"] = action.ReceiveResource.ToString(),
                    ["tradesUsed"] = current.ChoPhienMarketTradesUsed.ToString(),
                    ["maxTrades"] = maxTrades.ToString()
                })
        ];
    }

    public static IReadOnlyList<GameEvent> AdvanceChoPhienMarket(GameState state)
    {
        var events = new List<GameEvent>();
        Player current = state.GetCurrentPlayer();
        state.TurnState.MarkCompleted(current.Id);

        int n = state.Players.Count;
        int nextIdx = -1;
        for (int offset = 1; offset <= n; offset++)
        {
            int candidate = (state.TurnState.ChoPhienMarketPlayerIndex + offset) % n;
            Player p = state.Players[candidate];
            if (p.IsActiveForTurn && state.TurnState.PendingPlayers.Contains(p.Id))
            {
                nextIdx = candidate;
                break;
            }
        }

        if (nextIdx >= 0)
        {
            state.TurnState.SetChoPhienMarketPlayer(nextIdx);
            events.Add(state.CreateEvent(
                EventCode.PhaseChanged,
                EventVisibility.Public,
                state.Players[nextIdx].Id,
                publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.ChoPhienMarket) }));
            return events;
        }

        // All active players finished ChoPhien market trades -> start ChoPhienFreeTrade
        List<string> activeIds = state.Players.Where(p => p.IsActiveForTurn).Select(p => p.Id).ToList();
        if (activeIds.Count >= 2)
        {
            state.TurnState.TransitionTo(TurnPhase.ChoPhienFreeTrade);
            state.TurnState.SetPendingPlayers(activeIds);
            events.Add(state.CreateEvent(
                EventCode.ChoPhienFreeTradeStarted,
                EventVisibility.Public,
                null,
                publicPayload: new Dictionary<string, string>
                {
                    ["durationSeconds"] = state.Config.ChoPhienFreeTradeSeconds.ToString()
                }));
        }
        else
        {
            CompleteChoPhien(state, events);
        }

        return events;
    }

    private static IReadOnlyList<GameEvent> HandleEndFreeTrade(GameState state, EndChoPhienFreeTradeAction action)
    {
        if (state.TurnState.Phase != TurnPhase.ChoPhienFreeTrade)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "EndChoPhienFreeTrade is only valid during ChoPhienFreeTrade.");

        if (!state.TurnState.PendingPlayers.Contains(action.PlayerId))
            throw new InvalidMoveException(ErrorCode.NotYourTurn, $"Player {action.PlayerId} has already ended free trade.");

        state.TurnState.MarkCompleted(action.PlayerId);

        var events = new List<GameEvent>();
        if (state.TurnState.IsPhaseReady())
        {
            CompleteChoPhien(state, events);
        }

        return events;
    }

    public static void CompleteChoPhien(GameState state, List<GameEvent> events)
    {
        state.CancelPendingTradeOffers();
        foreach (Player p in state.Players)
        {
            p.ResetChoPhienMarketTrades();
        }

        state.TurnState.ResumeAfterChoPhien();

        // Ensure the resumed turn player is active; if they abandoned or went away during ChoPhien, advance to next active seat
        if (!state.GetCurrentPlayer().IsActiveForTurn)
        {
            int n = state.Players.Count;
            int startIdx = state.TurnState.CurrentPlayerIndex;
            int chosenIdx = -1;

            for (int offset = 1; offset < n; offset++)
            {
                int cand = (startIdx + offset) % n;
                if (state.Players[cand].IsActiveForTurn)
                {
                    chosenIdx = cand;
                    break;
                }
            }

            if (chosenIdx < 0)
            {
                for (int offset = 1; offset < n; offset++)
                {
                    int cand = (startIdx + offset) % n;
                    if (!state.Players[cand].IsAbandoned)
                    {
                        chosenIdx = cand;
                        break;
                    }
                }
            }

            if (chosenIdx >= 0)
            {
                state.TurnState.SetCurrentPlayerIndex(chosenIdx);
            }
        }

        events.Add(state.CreateEvent(
            EventCode.ChoPhienEnded,
            EventVisibility.Public,
            state.GetCurrentPlayer().Id));
        events.Add(state.CreateEvent(
            EventCode.PhaseChanged,
            EventVisibility.Public,
            state.GetCurrentPlayer().Id,
            publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.RollDice) }));
    }
}
