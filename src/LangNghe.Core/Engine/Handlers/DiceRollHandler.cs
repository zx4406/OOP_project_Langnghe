using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine.Handlers;

/// <summary>
/// Handles RollFirstPlayer, Snake-Draft Setup (Nha + Road), and RollDice (production + bank shortage + 7 NuocLon trigger).
/// </summary>
public sealed class DiceRollHandler : IActionHandler
{
    private readonly Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>> _dispatch;

    public DiceRollHandler()
    {
        _dispatch = new Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>>
        {
            [typeof(RollFirstPlayerAction)] = (s, a) => HandleRollFirstPlayer(s, (RollFirstPlayerAction)a),
            [typeof(SetupPlaceNhaAction)] = (s, a) => HandleSetupPlaceNha(s, (SetupPlaceNhaAction)a),
            [typeof(SetupPlaceRoadAction)] = (s, a) => HandleSetupPlaceRoad(s, (SetupPlaceRoadAction)a),
            [typeof(RollDiceAction)] = (s, a) => HandleRollDice(s, (RollDiceAction)a)
        };
    }

    public IReadOnlyCollection<Type> SupportedActionTypes => _dispatch.Keys;

    public IReadOnlyList<GameEvent> Handle(GameState state, GameAction action) =>
        _dispatch[action.GetType()](state, action);

    private static IReadOnlyList<GameEvent> HandleRollFirstPlayer(GameState state, RollFirstPlayerAction action)
    {
        if (state.TurnState.Phase != TurnPhase.RollFirstPlayer)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "RollFirstPlayer is only valid in RollFirstPlayer phase.");

        if (!state.TurnState.PendingPlayers.Contains(action.PlayerId))
            throw new InvalidMoveException(ErrorCode.NotYourTurn, $"Player {action.PlayerId} is not pending a first-player roll.");

        int d1 = state.Rng.Next(1, 7);
        int d2 = state.Rng.Next(1, 7);
        int sum = d1 + d2;
        state.TurnState.SetLastDice(d1, d2);
        state.TurnState.RecordFirstPlayerRoll(action.PlayerId, sum);

        var events = new List<GameEvent>
        {
            state.CreateEvent(
                EventCode.FirstPlayerRolled,
                EventVisibility.Public,
                action.PlayerId,
                publicPayload: new Dictionary<string, string>
                {
                    ["die1"] = d1.ToString(),
                    ["die2"] = d2.ToString(),
                    ["sum"] = sum.ToString()
                })
        };

        if (state.TurnState.IsPhaseReady())
        {
            TryResolveFirstPlayerRolls(state, events);
        }

        return events;
    }

    public static void TryResolveFirstPlayerRolls(GameState state, List<GameEvent> events)
    {
        var activeRolls = state.TurnState.FirstPlayerRolls
            .Where(kv => !state.GetPlayer(kv.Key).IsAbandoned)
            .ToList();

        if (activeRolls.Count == 0)
        {
            List<string> remainingIds = state.Players
                .Where(p => !p.IsAbandoned)
                .Select(p => p.Id)
                .ToList();
            if (remainingIds.Count == 1)
            {
                int soleIdx = state.GetPlayerIndex(remainingIds[0]);
                state.TurnState.StartSetup(soleIdx);
                events.Add(state.CreateEvent(
                    EventCode.FirstPlayerSelected,
                    EventVisibility.Public,
                    remainingIds[0],
                    publicPayload: new Dictionary<string, string> { ["winningRoll"] = "0" }));
                events.Add(state.CreateEvent(
                    EventCode.PhaseChanged,
                    EventVisibility.Public,
                    remainingIds[0],
                    publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.Setup) }));
            }
            else if (remainingIds.Count > 1)
            {
                state.TurnState.ResetFirstPlayerTieBreak(remainingIds);
            }

            return;
        }

        int maxRoll = activeRolls.Max(kv => kv.Value);
        List<string> winners = activeRolls
            .Where(kv => kv.Value == maxRoll)
            .Select(kv => kv.Key)
            .ToList();

        if (winners.Count == 1)
        {
            int firstIdx = state.GetPlayerIndex(winners[0]);
            state.TurnState.StartSetup(firstIdx);
            events.Add(state.CreateEvent(
                EventCode.FirstPlayerSelected,
                EventVisibility.Public,
                winners[0],
                publicPayload: new Dictionary<string, string>
                {
                    ["winningRoll"] = maxRoll.ToString()
                }));
            events.Add(state.CreateEvent(
                EventCode.PhaseChanged,
                EventVisibility.Public,
                winners[0],
                publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.Setup) }));
        }
        else
        {
            state.TurnState.ResetFirstPlayerTieBreak(winners);
        }
    }

    private static IReadOnlyList<GameEvent> HandleSetupPlaceNha(GameState state, SetupPlaceNhaAction action)
    {
        if (state.TurnState.Phase != TurnPhase.Setup)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "SetupPlaceNha is only valid in Setup phase.");

        Player current = state.GetCurrentPlayer();
        if (current.Id != action.PlayerId)
            throw new InvalidMoveException(ErrorCode.NotYourTurn, $"It is {current.Id}'s turn in Setup.");

        if (state.TurnState.ExpectingSetupRoad)
            throw new InvalidMoveException(ErrorCode.InvalidAction, "Must place Setup Road before placing another Nha.");

        var nha = new Nha(action.VertexId, current.Id);
        // Validate before consuming stock so stock stays clean on invalid vertex
        if (!state.Board.CanPlaceNha(action.VertexId, current.Id, isSetup: true))
        {
            state.Board.PlaceBuilding(nha, isSetup: true);
        }

        current.ConsumeStock(PieceStockType.Nha);
        state.Board.PlaceBuilding(nha, isSetup: true);
        state.TurnState.RecordSetupNhaPlaced(action.VertexId);

        var events = new List<GameEvent>
        {
            state.CreateEvent(
                EventCode.SetupNhaPlaced,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["vertexId"] = action.VertexId,
                    ["setupStep"] = state.TurnState.SetupStepIndex.ToString()
                })
        };

        // Second round of snake draft (SetupStepIndex >= playerCount): grant 1 raw card per adjacent resource tile
        int playerCount = state.Players.Count;
        if (state.TurnState.SetupStepIndex >= playerCount)
        {
            VertexTopology vertex = state.Board.Topology.Vertices[action.VertexId];
            var granted = new List<string>();
            foreach (string tileId in vertex.AdjacentTileIds)
            {
                ResourceType? resource = state.Board.Tiles[tileId].ProducedResource;
                if (resource.HasValue && state.Bank.HasEnoughRaw(resource.Value, 1))
                {
                    current.ReceiveRaw(resource.Value, 1, state.Bank);
                    granted.Add(resource.Value.ToString());
                }
            }

            if (granted.Count > 0)
            {
                events.Add(state.CreateEvent(
                    EventCode.SetupResourcesGranted,
                    EventVisibility.Public,
                    current.Id,
                    publicPayload: new Dictionary<string, string>
                    {
                        ["resources"] = string.Join(",", granted)
                    }));
            }
        }

        return events;
    }

    private static IReadOnlyList<GameEvent> HandleSetupPlaceRoad(GameState state, SetupPlaceRoadAction action)
    {
        if (state.TurnState.Phase != TurnPhase.Setup)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "SetupPlaceRoad is only valid in Setup phase.");

        Player current = state.GetCurrentPlayer();
        if (current.Id != action.PlayerId)
            throw new InvalidMoveException(ErrorCode.NotYourTurn, $"It is {current.Id}'s turn in Setup.");

        if (!state.TurnState.ExpectingSetupRoad || string.IsNullOrWhiteSpace(state.TurnState.PendingSetupAnchorVertexId))
            throw new InvalidMoveException(ErrorCode.InvalidAction, "Must place a Setup Nha before placing a Setup Road.");

        var road = new Road(action.EdgeId, current.Id);
        // Validate before consuming stock so stock stays clean on invalid edge
        if (!state.Board.CanPlacePathPiece(road, isSetup: true, state.TurnState.PendingSetupAnchorVertexId))
        {
            // Trigger exact domain error from Board
            state.Board.PlacePathPiece(road, isSetup: true, state.TurnState.PendingSetupAnchorVertexId);
        }

        current.ConsumeStock(PieceStockType.Road);
        state.Board.PlacePathPiece(road, isSetup: true, state.TurnState.PendingSetupAnchorVertexId);

        var events = new List<GameEvent>
        {
            state.CreateEvent(
                EventCode.SetupRoadPlaced,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["edgeId"] = action.EdgeId
                })
        };

        AdvanceSetupStepSkippingAbandoned(state, events);

        return events;
    }

    public static void AdvanceSetupStepSkippingAbandoned(GameState state, List<GameEvent> events)
    {
        int n = state.Players.Count;
        int maxSteps = 2 * n;
        int guard = 0;

        while (guard++ <= maxSteps && state.TurnState.Phase == TurnPhase.Setup)
        {
            int nextStep = state.TurnState.SetupStepIndex + 1;
            bool setupFinished = nextStep >= maxSteps;

            int nextPlayerIndex;
            if (setupFinished)
            {
                nextPlayerIndex = state.TurnState.CurrentPlayerIndex;
            }
            else if (nextStep < n)
            {
                nextPlayerIndex = (state.TurnState.CurrentPlayerIndex + 1) % n;
            }
            else if (nextStep == n)
            {
                // Snake reversal: last player places their 2nd Nha immediately
                nextPlayerIndex = state.TurnState.CurrentPlayerIndex;
            }
            else
            {
                nextPlayerIndex = (state.TurnState.CurrentPlayerIndex - 1 + n) % n;
            }

            state.TurnState.AdvanceSetupStep(nextPlayerIndex, setupFinished);

            if (setupFinished)
            {
                if (!state.GetCurrentPlayer().IsActiveForTurn)
                {
                    int startIdx = state.TurnState.CurrentPlayerIndex;
                    for (int offset = 1; offset < n; offset++)
                    {
                        int cand = (startIdx + offset) % n;
                        if (state.Players[cand].IsActiveForTurn)
                        {
                            state.TurnState.SetCurrentPlayerIndex(cand);
                            break;
                        }
                    }
                }

                events.Add(state.CreateEvent(
                    EventCode.PhaseChanged,
                    EventVisibility.Public,
                    state.GetCurrentPlayer().Id,
                    publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.RollDice) }));
                return;
            }

            if (!state.GetCurrentPlayer().IsAbandoned)
            {
                return;
            }
        }
    }

    private static IReadOnlyList<GameEvent> HandleRollDice(GameState state, RollDiceAction action)
    {
        if (state.TurnState.Phase != TurnPhase.RollDice)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "RollDice is only valid in RollDice phase.");

        Player current = state.GetCurrentPlayer();
        if (current.Id != action.PlayerId)
            throw new InvalidMoveException(ErrorCode.NotYourTurn, $"It is {current.Id}'s turn to roll dice.");

        int d1 = state.Rng.Next(1, 7);
        int d2 = state.Rng.Next(1, 7);
        int sum = d1 + d2;
        state.TurnState.SetLastDice(d1, d2);

        var events = new List<GameEvent>
        {
            state.CreateEvent(
                EventCode.DiceRolled,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["die1"] = d1.ToString(),
                    ["die2"] = d2.ToString(),
                    ["sum"] = sum.ToString()
                })
        };

        if (sum == 7)
        {
            events.Add(state.CreateEvent(
                EventCode.NuocLonTriggered,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string> { ["sum"] = "7" }));

            var pendingDiscardPlayers = new List<string>();
            foreach (Player p in state.Players)
            {
                if (p.IsAbandoned) continue;

                int limit = GetHandDiscardLimit(state, p);
                int required = NuocLonHandler.ComputeRequiredDiscardCount(p, limit);
                if (required <= 0) continue;

                if (p.Presence == PlayerPresence.TemporarilyAway)
                {
                    // Rule 13.1: Temporarily away players auto-discard least valuable cards immediately
                    int autoDiscarded = NuocLonHandler.AutoDiscardForPlayer(state, p, required);
                    events.Add(state.CreateEvent(
                        EventCode.CardsDiscarded,
                        EventVisibility.Public,
                        p.Id,
                        publicPayload: new Dictionary<string, string>
                        {
                            ["count"] = autoDiscarded.ToString(),
                            ["auto"] = "true"
                        }));
                }
                else
                {
                    pendingDiscardPlayers.Add(p.Id);
                }
            }

            if (pendingDiscardPlayers.Count > 0)
            {
                state.TurnState.TransitionTo(TurnPhase.NuocLonDiscard);
                state.TurnState.SetPendingPlayers(pendingDiscardPlayers);
                events.Add(state.CreateEvent(
                    EventCode.PhaseChanged,
                    EventVisibility.Public,
                    current.Id,
                    publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.NuocLonDiscard) }));
            }
            else
            {
                state.TurnState.TransitionTo(TurnPhase.NuocLonMove);
                events.Add(state.CreateEvent(
                    EventCode.PhaseChanged,
                    EventVisibility.Public,
                    current.Id,
                    publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.NuocLonMove) }));
            }

            return events;
        }

        // Normal resource production for matching non-flooded tiles
        ProduceResourcesForRoll(state, sum, events);

        state.TurnState.TransitionTo(TurnPhase.Trade);
        events.Add(state.CreateEvent(
            EventCode.PhaseChanged,
            EventVisibility.Public,
            current.Id,
            publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.Trade) }));

        return events;
    }

    public static int GetHandDiscardLimit(GameState state, Player player) =>
        state.Board.PlayerHasDinhBenefit(player.Id, DinhBenefit.KhoThoc)
            ? state.Config.KhoThocHandDiscardLimit
            : state.Config.DefaultHandDiscardLimit;

    private static void ProduceResourcesForRoll(GameState state, int rollSum, List<GameEvent> events)
    {
        // Map: ResourceType -> (PlayerId -> total demanded)
        var demandsByResource = new Dictionary<ResourceType, Dictionary<string, int>>();

        foreach (Tile tile in state.Board.Tiles.Values)
        {
            if (tile.NumberToken != rollSum || tile.TileId == state.Board.NuocLonTileId)
            {
                continue;
            }

            ResourceType? res = tile.ProducedResource;
            if (!res.HasValue) continue;

            foreach (string vertexId in state.Board.Topology.TileVertices[tile.TileId])
            {
                if (!state.Board.Buildings.TryGetValue(vertexId, out Building? building))
                    continue;

                Player owner = state.GetPlayer(building.OwnerId);
                // Rule 13.2: Abandoned buildings do NOT produce
                if (owner.IsAbandoned) continue;

                int yield = building.GetProductionYield();
                if (!demandsByResource.TryGetValue(res.Value, out var perPlayer))
                {
                    perPlayer = new Dictionary<string, int>(StringComparer.Ordinal);
                    demandsByResource[res.Value] = perPlayer;
                }

                perPlayer[owner.Id] = perPlayer.GetValueOrDefault(owner.Id) + yield;
            }
        }

        var totalReceivedByPlayer = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach ((ResourceType res, Dictionary<string, int> perPlayer) in demandsByResource)
        {
            int totalDemanded = perPlayer.Values.Sum();
            int available = state.Bank.GetRawCount(res);

            if (available >= totalDemanded)
            {
                foreach ((string playerId, int qty) in perPlayer)
                {
                    Player p = state.GetPlayer(playerId);
                    p.ReceiveRaw(res, qty, state.Bank);
                    totalReceivedByPlayer[playerId] = totalReceivedByPlayer.GetValueOrDefault(playerId) + qty;
                }
            }
            else if (perPlayer.Count == 1 && available > 0)
            {
                // GDD Section 6: if only 1 player receives that resource, they get the remaining supply
                (string solePlayerId, _) = perPlayer.First();
                Player solePlayer = state.GetPlayer(solePlayerId);
                solePlayer.ReceiveRaw(res, available, state.Bank);
                totalReceivedByPlayer[solePlayerId] = totalReceivedByPlayer.GetValueOrDefault(solePlayerId) + available;

                events.Add(state.CreateEvent(
                    EventCode.BankShortage,
                    EventVisibility.Public,
                    solePlayerId,
                    publicPayload: new Dictionary<string, string>
                    {
                        ["resource"] = res.ToString(),
                        ["granted"] = available.ToString()
                    }));
            }
            else
            {
                // GDD Section 6: >= 2 players short -> nobody receives this resource
                events.Add(state.CreateEvent(
                    EventCode.BankShortage,
                    EventVisibility.Public,
                    null,
                    publicPayload: new Dictionary<string, string>
                    {
                        ["resource"] = res.ToString(),
                        ["granted"] = "0"
                    }));
            }
        }

        foreach ((string playerId, int receivedCount) in totalReceivedByPlayer)
        {
            Player p = state.GetPlayer(playerId);
            p.RecordSingleRollProduction(receivedCount);
            events.Add(state.CreateEvent(
                EventCode.ResourcesProduced,
                EventVisibility.Public,
                playerId,
                publicPayload: new Dictionary<string, string>
                {
                    ["roll"] = rollSum.ToString(),
                    ["count"] = receivedCount.ToString()
                }));
        }
    }
}
