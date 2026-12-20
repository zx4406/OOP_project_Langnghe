using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine.Handlers;

/// <summary>
/// Handles EndPhase, SetAway, Abandon (village abandonment returning cards & HoiLang),
/// and server-only TimeoutAction so matches never softlock.
/// </summary>
public sealed class TimeoutAndAbandonHandler : IActionHandler
{
    private readonly Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>> _dispatch;

    public TimeoutAndAbandonHandler()
    {
        _dispatch = new Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>>
        {
            [typeof(EndPhaseAction)] = (s, a) => HandleEndPhase(s, (EndPhaseAction)a),
            [typeof(SetAwayAction)] = (s, a) => HandleSetAway(s, (SetAwayAction)a),
            [typeof(AbandonAction)] = (s, a) => HandleAbandon(s, (AbandonAction)a),
            [typeof(TimeoutAction)] = (s, a) => HandleTimeout(s, (TimeoutAction)a)
        };
    }

    public IReadOnlyCollection<Type> SupportedActionTypes => _dispatch.Keys;

    public IReadOnlyList<GameEvent> Handle(GameState state, GameAction action) =>
        _dispatch[action.GetType()](state, action);

    private static IReadOnlyList<GameEvent> HandleEndPhase(GameState state, EndPhaseAction action)
    {
        TurnPhase phase = state.TurnState.Phase;

        if (phase == TurnPhase.ChoPhienFreeTrade)
        {
            if (!state.TurnState.PendingPlayers.Contains(action.PlayerId))
                throw new InvalidMoveException(ErrorCode.NotYourTurn, $"Player {action.PlayerId} is not pending in ChoPhienFreeTrade.");

            state.TurnState.MarkCompleted(action.PlayerId);
            var freeEvents = new List<GameEvent>();
            if (state.TurnState.IsPhaseReady())
            {
                ChoPhienHandler.CompleteChoPhien(state, freeEvents);
            }

            return freeEvents;
        }

        Player current = state.GetCurrentPlayer();
        if (current.Id != action.PlayerId)
            throw new InvalidMoveException(ErrorCode.NotYourTurn, $"Only active player {current.Id} may end phase {phase}.");

        if (phase == TurnPhase.Trade)
        {
            var events = new List<GameEvent>();
            IReadOnlyList<TradeOffer> cancelled = state.CancelPendingTradeOffers();
            foreach (TradeOffer offer in cancelled)
            {
                events.Add(state.CreateEvent(
                    EventCode.TradeCancelled,
                    EventVisibility.Public,
                    current.Id,
                    publicPayload: new Dictionary<string, string> { ["offerId"] = offer.Id }));
            }

            state.TurnState.TransitionTo(TurnPhase.BuildAndAction);
            events.Add(state.CreateEvent(
                EventCode.PhaseChanged,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.BuildAndAction) }));
            return events;
        }

        if (phase == TurnPhase.BuildAndAction)
        {
            return ConcludeTurnAndAdvance(state, current);
        }

        if (phase == TurnPhase.ChoPhienMarket)
        {
            return ChoPhienHandler.AdvanceChoPhienMarket(state);
        }

        throw new InvalidMoveException(ErrorCode.InvalidPhase, $"Cannot manually end phase {phase}.");
    }

    private static IReadOnlyList<GameEvent> HandleSetAway(GameState state, SetAwayAction action)
    {
        Player player = state.GetPlayer(action.PlayerId);
        if (player.IsAbandoned)
            throw new InvalidMoveException(ErrorCode.PlayerAbandoned, $"Player {player.Id} has already abandoned the match.");

        var events = new List<GameEvent>();

        if (!action.IsAway)
        {
            player.ApplyPresence(PlayerPresence.Active);
            events.Add(state.CreateEvent(
                EventCode.PlayerReturned,
                EventVisibility.Public,
                player.Id));
            return events;
        }

        PlayerPresence targetPresence = action.EnableBotTakeover
            ? PlayerPresence.BotTakeover
            : PlayerPresence.TemporarilyAway;

        player.ApplyPresence(targetPresence);
        events.Add(state.CreateEvent(
            EventCode.PlayerAway,
            EventVisibility.Public,
            player.Id,
            publicPayload: new Dictionary<string, string>
            {
                ["presence"] = targetPresence.ToString()
            }));

        if (targetPresence == PlayerPresence.TemporarilyAway)
        {
            // Cancel trade offers directed at away player
            state.CancelPendingTradeOffers(o => o.ToPlayerId == player.Id || o.FromPlayerId == player.Id);

            if (state.TurnState.Phase == TurnPhase.RollFirstPlayer && state.TurnState.PendingPlayers.Contains(player.Id))
            {
                var diceHandler = new DiceRollHandler();
                events.AddRange(diceHandler.Handle(state, new RollFirstPlayerAction(player.Id)));
                AutoAdvanceSetupForAwayPlayer(state, events);
            }
            else if (state.TurnState.Phase == TurnPhase.Setup && state.GetCurrentPlayer().Id == player.Id)
            {
                AutoAdvanceSetupForAwayPlayer(state, events);
            }
            else if (state.TurnState.Phase == TurnPhase.NuocLonDiscard && state.TurnState.PendingPlayers.Contains(player.Id))
            {
                int limit = DiceRollHandler.GetHandDiscardLimit(state, player);
                int required = NuocLonHandler.ComputeRequiredDiscardCount(player, limit);
                int discarded = NuocLonHandler.AutoDiscardForPlayer(state, player, required);
                state.TurnState.MarkCompleted(player.Id);
                events.Add(state.CreateEvent(
                    EventCode.CardsDiscarded,
                    EventVisibility.Public,
                    player.Id,
                    publicPayload: new Dictionary<string, string>
                    {
                        ["count"] = discarded.ToString(),
                        ["auto"] = "true"
                    }));

                CompleteNuocLonDiscardIfReady(state, events);
            }
            else if (state.TurnState.Phase == TurnPhase.ChoPhienMarket)
            {
                if (state.GetCurrentPlayer().Id == player.Id)
                {
                    events.AddRange(ChoPhienHandler.AdvanceChoPhienMarket(state));
                }
                else if (state.TurnState.PendingPlayers.Contains(player.Id))
                {
                    state.TurnState.MarkCompleted(player.Id);
                }
            }
            else if (state.TurnState.Phase == TurnPhase.ChoPhienFreeTrade && state.TurnState.PendingPlayers.Contains(player.Id))
            {
                state.TurnState.MarkCompleted(player.Id);
                if (state.TurnState.IsPhaseReady())
                {
                    ChoPhienHandler.CompleteChoPhien(state, events);
                }
            }
            else if (state.GetCurrentPlayer().Id == player.Id &&
                     state.TurnState.Phase is TurnPhase.RollDice or TurnPhase.NuocLonMove or TurnPhase.Trade or TurnPhase.BuildAndAction)
            {
                if (state.TurnState.Phase == TurnPhase.NuocLonMove)
                {
                    state.TurnState.TransitionTo(TurnPhase.Trade);
                    state.TurnState.TransitionTo(TurnPhase.BuildAndAction);
                }
                else if (state.TurnState.Phase == TurnPhase.Trade)
                {
                    state.TurnState.TransitionTo(TurnPhase.BuildAndAction);
                }

                events.AddRange(ConcludeTurnAndAdvance(state, player));
            }
        }

        return events;
    }

    private static IReadOnlyList<GameEvent> HandleAbandon(GameState state, AbandonAction action)
    {
        Player player = state.GetPlayer(action.PlayerId);
        if (player.IsAbandoned)
            throw new InvalidMoveException(ErrorCode.PlayerAbandoned, $"Player {player.Id} already abandoned.");

        var events = new List<GameEvent>();
        AbandonPlayerInternal(state, player, events);

        // If >= 2 active players remain, keep the match flowing without stalling
        int remaining = state.Players.Count(p => !p.IsAbandoned);
        if (remaining >= 2)
        {
            AdvancePastAbandonedPlayerIfNeeded(state, player, events);
        }

        return events;
    }

    private static IReadOnlyList<GameEvent> HandleTimeout(GameState state, TimeoutAction action)
    {
        if (state.TurnState.Phase != action.ExpectedPhase)
        {
            throw new InvalidMoveException(ErrorCode.InvalidPhase,
                $"Stale timeout for {action.ExpectedPhase}; current phase is {state.TurnState.Phase}.");
        }

        var events = new List<GameEvent>
        {
            state.CreateEvent(
                EventCode.PhaseTimedOut,
                EventVisibility.Public,
                action.PlayerId,
                publicPayload: new Dictionary<string, string>
                {
                    ["phase"] = action.ExpectedPhase.ToString()
                })
        };

        switch (action.ExpectedPhase)
        {
            case TurnPhase.RollFirstPlayer:
            {
                var diceHandler = new DiceRollHandler();
                foreach (string pid in state.TurnState.PendingPlayers.ToArray())
                {
                    if (pid == action.PlayerId || string.IsNullOrWhiteSpace(action.PlayerId))
                    {
                        events.AddRange(diceHandler.Handle(state, new RollFirstPlayerAction(pid)));
                    }
                }

                break;
            }
            case TurnPhase.Setup:
            {
                Player current = state.GetCurrentPlayer();
                var diceHandler = new DiceRollHandler();
                if (!state.TurnState.ExpectingSetupRoad)
                {
                    string? legalVertex = state.Board.Topology.Vertices.Keys
                        .OrderBy(id => id, StringComparer.Ordinal)
                        .FirstOrDefault(v => state.Board.CanPlaceNha(v, current.Id, isSetup: true));
                    if (legalVertex is not null)
                    {
                        events.AddRange(diceHandler.Handle(state, new SetupPlaceNhaAction(current.Id, legalVertex)));
                    }
                }
                else if (state.TurnState.PendingSetupAnchorVertexId is string anchor)
                {
                    string? legalEdge = state.Board.Topology.Vertices[anchor].AdjacentEdgeIds
                        .FirstOrDefault(eid => state.Board.CanPlacePathPiece(new Road(eid, current.Id), isSetup: true, anchor));
                    if (legalEdge is not null)
                    {
                        events.AddRange(diceHandler.Handle(state, new SetupPlaceRoadAction(current.Id, legalEdge)));
                    }
                }

                break;
            }
            case TurnPhase.RollDice:
            {
                Player current = state.GetCurrentPlayer();
                bool abandoned = current.RecordMissedTurn(state.Config.MissedTurnsToAbandon);
                if (abandoned)
                {
                    AbandonPlayerInternal(state, current, events);
                    if (state.Players.Count(p => !p.IsAbandoned) >= 2)
                    {
                        events.AddRange(ConcludeTurnAndAdvance(state, current));
                    }
                }
                else
                {
                    events.Add(state.CreateEvent(EventCode.PlayerAway, EventVisibility.Public, current.Id,
                        publicPayload: new Dictionary<string, string> { ["missedTurns"] = current.MissedTurns.ToString() }));
                    events.AddRange(ConcludeTurnAndAdvance(state, current));
                }

                break;
            }
            case TurnPhase.NuocLonDiscard:
            {
                IEnumerable<string> targets = string.IsNullOrWhiteSpace(action.PlayerId)
                    ? state.TurnState.PendingPlayers.ToArray()
                    : [action.PlayerId];

                foreach (string pid in targets)
                {
                    if (!state.TurnState.PendingPlayers.Contains(pid)) continue;
                    Player p = state.GetPlayer(pid);
                    int limit = DiceRollHandler.GetHandDiscardLimit(state, p);
                    int required = NuocLonHandler.ComputeRequiredDiscardCount(p, limit);
                    int count = NuocLonHandler.AutoDiscardForPlayer(state, p, required);
                    state.TurnState.MarkCompleted(pid);
                    events.Add(state.CreateEvent(
                        EventCode.CardsDiscarded,
                        EventVisibility.Public,
                        pid,
                        publicPayload: new Dictionary<string, string>
                        {
                            ["count"] = count.ToString(),
                            ["auto"] = "true"
                        }));
                }

                if (state.TurnState.IsPhaseReady())
                {
                    CompleteNuocLonDiscardIfReady(state, events);
                }

                break;
            }
            case TurnPhase.NuocLonMove:
            {
                Player current = state.GetCurrentPlayer();
                string? legalTile = state.Board.Tiles.Keys
                    .OrderBy(id => id, StringComparer.Ordinal)
                    .FirstOrDefault(tid => state.Board.CanMoveNuocLon(tid));
                if (legalTile is not null)
                {
                    var nlHandler = new NuocLonHandler();
                    events.AddRange(nlHandler.Handle(state, new MoveNuocLonAction(current.Id, legalTile)));
                }

                break;
            }
            case TurnPhase.Trade:
            {
                Player current = state.GetCurrentPlayer();
                events.AddRange(HandleEndPhase(state, new EndPhaseAction(current.Id)));
                break;
            }
            case TurnPhase.BuildAndAction:
            {
                Player current = state.GetCurrentPlayer();
                events.AddRange(ConcludeTurnAndAdvance(state, current));
                break;
            }
            case TurnPhase.ChoPhienMarket:
            {
                events.AddRange(ChoPhienHandler.AdvanceChoPhienMarket(state));
                break;
            }
            case TurnPhase.ChoPhienFreeTrade:
            {
                ChoPhienHandler.CompleteChoPhien(state, events);
                break;
            }
            default:
                throw new InvalidMoveException(ErrorCode.InvalidPhase, $"Timeout not applicable in {action.ExpectedPhase}.");
        }

        return events;
    }

    public static IReadOnlyList<GameEvent> ConcludeTurnAndAdvance(GameState state, Player endingPlayer)
    {
        var events = new List<GameEvent>();

        // 1. Rotate and spoil Ca for the ending player (GDD Section 4)
        int spoiledFish = endingPlayer.Hand.RotateAndSpoilFish(endingPlayer.Clan.IsFishImmuneToSpoilage());
        if (spoiledFish > 0)
        {
            state.Bank.ReturnRaw(ResourceType.Ca, spoiledFish);
            events.Add(state.CreateEvent(
                EventCode.FishSpoiled,
                EventVisibility.Public,
                endingPlayer.Id,
                publicPayload: new Dictionary<string, string> { ["count"] = spoiledFish.ToString() }));
        }

        // 2. Reset turn flags & XuongNghe usage & cancel lingering trade offers
        endingPlayer.ResetTurnFlags();
        state.Board.ResetTurnXuongNgheUsage(endingPlayer.Id);
        state.CancelPendingTradeOffers();

        events.Add(state.CreateEvent(
            EventCode.TurnEnded,
            EventVisibility.Public,
            endingPlayer.Id));

        // 3. Find next active player (skipping TemporarilyAway [recording missed turns] & Abandoned)
        int n = state.Players.Count;
        int currentIdx = state.TurnState.CurrentPlayerIndex;
        int turnsAdvanced = 1;

        int nextIdx = (currentIdx + 1) % n;
        int safety = 0;

        while (safety < n)
        {
            Player candidate = state.Players[nextIdx];
            if (candidate.IsActiveForTurn)
            {
                break;
            }

            if (candidate.Presence == PlayerPresence.TemporarilyAway)
            {
                bool becameAbandoned = candidate.RecordMissedTurn(state.Config.MissedTurnsToAbandon);
                if (becameAbandoned)
                {
                    AbandonPlayerInternal(state, candidate, events);
                    if (state.Players.Count(p => !p.IsAbandoned) <= 1)
                    {
                        return events;
                    }
                }
            }

            turnsAdvanced++;
            nextIdx = (nextIdx + 1) % n;
            safety++;
        }

        int totalTurnsInRound = state.TurnState.TurnsCompletedInCurrentRound + turnsAdvanced;
        bool roundCompleted = totalTurnsInRound >= n;

        int roundsAfter = state.TurnState.RoundsCompletedSinceChoPhien + (roundCompleted ? 1 : 0);
        bool triggerChoPhien = roundCompleted &&
                               roundsAfter >= state.Config.ChoPhienIntervalRounds &&
                               state.Players.Count(p => p.IsActiveForTurn) >= 2;

        int choPhienStartIdx = nextIdx;
        state.TurnState.AdvanceToNextTurn(
            nextIdx,
            roundCompleted,
            triggerChoPhien,
            choPhienStartIdx,
            turnsAdvanced,
            n);

        if (triggerChoPhien)
        {
            foreach (Player p in state.Players)
            {
                p.ResetChoPhienMarketTrades();
            }

            List<string> marketParticipants = state.Players
                .Where(p => p.IsActiveForTurn)
                .Select(p => p.Id)
                .ToList();
            state.TurnState.SetPendingPlayers(marketParticipants);

            events.Add(state.CreateEvent(
                EventCode.ChoPhienStarted,
                EventVisibility.Public,
                state.Players[choPhienStartIdx].Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["round"] = state.TurnState.Round.ToString()
                }));
            events.Add(state.CreateEvent(
                EventCode.PhaseChanged,
                EventVisibility.Public,
                state.Players[choPhienStartIdx].Id,
                publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.ChoPhienMarket) }));
        }
        else
        {
            events.Add(state.CreateEvent(
                EventCode.PhaseChanged,
                EventVisibility.Public,
                state.GetCurrentPlayer().Id,
                publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.RollDice) }));
        }

        return events;
    }

    public static void AbandonPlayerInternal(GameState state, Player player, List<GameEvent> events)
    {
        player.ApplyPresence(PlayerPresence.Abandoned);

        // Return all raw cards to Bank
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            int count = player.Hand.GetRaw(res);
            if (count > 0)
            {
                player.PayRaw(res, count, state.Bank);
            }
        }

        // Return all luxury goods to Bank
        foreach (GoodsType goods in Enum.GetValues<GoodsType>())
        {
            int count = player.Hand.GetGoods(goods);
            if (count > 0)
            {
                player.PayGoods(goods, count, state.Bank);
            }
        }

        // Return all HuongUoc cards to bottom of deck
        foreach (HuongUocHandEntry entry in player.Hand.RemoveAllHuongUoc())
        {
            state.HuongUocDeck.AddToBottom(entry.Card);
        }

        // Return any HoiLang cards to center table
        foreach (HoiLangSlot slot in state.ActiveHoiLangs)
        {
            if (slot.HolderPlayerId == player.Id)
            {
                slot.ClearHolder();
                events.Add(state.CreateEvent(
                    EventCode.HoiLangReturned,
                    EventVisibility.Public,
                    player.Id,
                    publicPayload: new Dictionary<string, string>
                    {
                        ["hoiLang"] = slot.Card.Type.ToString(),
                        ["reason"] = "Abandoned"
                    }));
            }
        }

        state.CancelPendingTradeOffers(o => o.FromPlayerId == player.Id || o.ToPlayerId == player.Id);

        events.Add(state.CreateEvent(
            EventCode.PlayerAbandoned,
            EventVisibility.Public,
            player.Id));
    }

    public static void CompleteNuocLonDiscardIfReady(GameState state, List<GameEvent> events)
    {
        if (!state.TurnState.IsPhaseReady())
        {
            return;
        }

        state.TurnState.TransitionTo(TurnPhase.NuocLonMove);
        events.Add(state.CreateEvent(
            EventCode.PhaseChanged,
            EventVisibility.Public,
            state.GetCurrentPlayer().Id,
            publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.NuocLonMove) }));

        Player current = state.GetCurrentPlayer();
        if (!current.IsActiveForTurn && state.Players.Count(p => !p.IsAbandoned) >= 2)
        {
            state.TurnState.TransitionTo(TurnPhase.Trade);
            state.TurnState.TransitionTo(TurnPhase.BuildAndAction);
            events.AddRange(ConcludeTurnAndAdvance(state, current));
        }
    }

    private static void AutoAdvanceSetupForAwayPlayer(GameState state, List<GameEvent> events)
    {
        var diceHandler = new DiceRollHandler();
        int guard = 0;
        while (guard++ < state.Players.Count * 4 &&
               state.TurnState.Phase == TurnPhase.Setup &&
               state.GetCurrentPlayer().Presence == PlayerPresence.TemporarilyAway)
        {
            Player current = state.GetCurrentPlayer();
            if (!state.TurnState.ExpectingSetupRoad)
            {
                string? legalVertex = state.Board.Topology.Vertices.Keys
                    .OrderBy(id => id, StringComparer.Ordinal)
                    .FirstOrDefault(v => state.Board.CanPlaceNha(v, current.Id, isSetup: true));
                if (legalVertex is null) break;
                events.AddRange(diceHandler.Handle(state, new SetupPlaceNhaAction(current.Id, legalVertex)));
            }
            else if (state.TurnState.PendingSetupAnchorVertexId is string anchor)
            {
                string? legalEdge = state.Board.Topology.Vertices[anchor].AdjacentEdgeIds
                    .FirstOrDefault(eid => state.Board.CanPlacePathPiece(new Road(eid, current.Id), isSetup: true, anchor));
                if (legalEdge is null) break;
                events.AddRange(diceHandler.Handle(state, new SetupPlaceRoadAction(current.Id, legalEdge)));
            }
            else
            {
                break;
            }
        }
    }

    private static void AdvancePastAbandonedPlayerIfNeeded(GameState state, Player abandonedPlayer, List<GameEvent> events)
    {
        TurnPhase phase = state.TurnState.Phase;
        if (phase == TurnPhase.RollFirstPlayer)
        {
            state.TurnState.RemoveFirstPlayerContender(abandonedPlayer.Id);
            if (state.TurnState.IsPhaseReady())
            {
                DiceRollHandler.TryResolveFirstPlayerRolls(state, events);
                AutoAdvanceSetupForAwayPlayer(state, events);
            }
        }
        else if (phase == TurnPhase.Setup)
        {
            if (state.GetCurrentPlayer().Id == abandonedPlayer.Id)
            {
                DiceRollHandler.AdvanceSetupStepSkippingAbandoned(state, events);
                AutoAdvanceSetupForAwayPlayer(state, events);
            }
        }
        else if (phase == TurnPhase.NuocLonDiscard && state.TurnState.PendingPlayers.Contains(abandonedPlayer.Id))
        {
            state.TurnState.MarkCompleted(abandonedPlayer.Id);
            CompleteNuocLonDiscardIfReady(state, events);
        }
        else if (phase == TurnPhase.ChoPhienFreeTrade && state.TurnState.PendingPlayers.Contains(abandonedPlayer.Id))
        {
            state.TurnState.MarkCompleted(abandonedPlayer.Id);
            if (state.TurnState.IsPhaseReady())
            {
                ChoPhienHandler.CompleteChoPhien(state, events);
            }
        }
        else if (phase == TurnPhase.ChoPhienMarket)
        {
            if (state.GetCurrentPlayer().Id == abandonedPlayer.Id)
            {
                events.AddRange(ChoPhienHandler.AdvanceChoPhienMarket(state));
            }
            else if (state.TurnState.PendingPlayers.Contains(abandonedPlayer.Id))
            {
                state.TurnState.MarkCompleted(abandonedPlayer.Id);
            }
        }
        else if (state.GetCurrentPlayer().Id == abandonedPlayer.Id &&
                 phase is TurnPhase.RollDice or TurnPhase.NuocLonMove or TurnPhase.Trade or TurnPhase.BuildAndAction)
        {
            if (phase == TurnPhase.NuocLonMove)
            {
                state.TurnState.TransitionTo(TurnPhase.Trade);
                state.TurnState.TransitionTo(TurnPhase.BuildAndAction);
            }
            else if (phase == TurnPhase.Trade)
            {
                state.TurnState.TransitionTo(TurnPhase.BuildAndAction);
            }

            events.AddRange(ConcludeTurnAndAdvance(state, abandonedPlayer));
        }
    }
}
