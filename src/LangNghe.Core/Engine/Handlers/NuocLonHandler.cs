using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine.Handlers;

/// <summary>
/// Handles NuocLonDiscard (7-card / 9-card KhoThoc discard with ChaiLuoi fish immunity)
/// and NuocLonMove (blocking Dike-protected tiles + granting Alluvial bonus).
/// </summary>
public sealed class NuocLonHandler : IActionHandler
{
    private readonly Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>> _dispatch;

    public NuocLonHandler()
    {
        _dispatch = new Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>>
        {
            [typeof(DiscardCardsAction)] = (s, a) => HandleDiscard(s, (DiscardCardsAction)a),
            [typeof(MoveNuocLonAction)] = (s, a) => HandleMoveNuocLon(s, (MoveNuocLonAction)a)
        };
    }

    public IReadOnlyCollection<Type> SupportedActionTypes => _dispatch.Keys;

    public IReadOnlyList<GameEvent> Handle(GameState state, GameAction action) =>
        _dispatch[action.GetType()](state, action);

    public static int ComputeRequiredDiscardCount(Player player, int handLimit)
    {
        int total = player.Hand.CountTotal();
        if (total <= handLimit)
        {
            return 0;
        }

        int half = total / 2;
        if (player.Clan.IsFishImmuneToNuocLonDiscard())
        {
            int discardable = total - player.Hand.GetRaw(ResourceType.Ca);
            return Math.Min(half, discardable);
        }

        return half;
    }

    public static int AutoDiscardForPlayer(GameState state, Player player, int requiredCount)
    {
        int remaining = requiredCount;
        // Priority: lowest value first -> Ca (unless immune) -> raw resources -> luxury goods
        ResourceType[] rawOrder = player.Clan.IsFishImmuneToNuocLonDiscard()
            ? [ResourceType.Lua, ResourceType.Tre, ResourceType.Gom, ResourceType.To]
            : [ResourceType.Ca, ResourceType.Lua, ResourceType.Tre, ResourceType.Gom, ResourceType.To];

        foreach (ResourceType res in rawOrder)
        {
            if (remaining <= 0) break;
            int have = player.Hand.GetRaw(res);
            int take = Math.Min(have, remaining);
            if (take > 0)
            {
                player.PayRaw(res, take, state.Bank);
                remaining -= take;
            }
        }

        foreach (GoodsType goods in Enum.GetValues<GoodsType>())
        {
            if (remaining <= 0) break;
            int have = player.Hand.GetGoods(goods);
            int take = Math.Min(have, remaining);
            if (take > 0)
            {
                player.PayGoods(goods, take, state.Bank);
                remaining -= take;
            }
        }

        return requiredCount - remaining;
    }

    private static IReadOnlyList<GameEvent> HandleDiscard(GameState state, DiscardCardsAction action)
    {
        if (state.TurnState.Phase != TurnPhase.NuocLonDiscard)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "DiscardCards is only valid in NuocLonDiscard phase.");

        if (!state.TurnState.PendingPlayers.Contains(action.PlayerId))
            throw new InvalidMoveException(ErrorCode.NotYourTurn, $"Player {action.PlayerId} does not need to discard.");

        Player player = state.GetPlayer(action.PlayerId);
        int limit = DiceRollHandler.GetHandDiscardLimit(state, player);
        int required = ComputeRequiredDiscardCount(player, limit);

        var rawToDiscard = action.RawCards ?? new Dictionary<ResourceType, int>();
        var goodsToDiscard = action.GoodsCards ?? new Dictionary<GoodsType, int>();

        if (rawToDiscard.Values.Any(v => v < 0) || goodsToDiscard.Values.Any(v => v < 0))
            throw new InvalidMoveException(ErrorCode.InvalidDiscardCount, "Discard counts cannot be negative.");

        if (player.Clan.IsFishImmuneToNuocLonDiscard() && rawToDiscard.GetValueOrDefault(ResourceType.Ca) > 0)
            throw new InvalidMoveException(ErrorCode.ChaiLuoiCannotDiscardCa, "ChaiLuoi players cannot lose Ca to NuocLon.");

        int submitted = rawToDiscard.Values.Sum() + goodsToDiscard.Values.Sum();
        if (submitted != required)
        {
            throw new InvalidMoveException(ErrorCode.InvalidDiscardCount,
                $"Player {player.Id} must discard exactly {required} cards (submitted {submitted}).");
        }

        if (!player.Hand.HasRaw(rawToDiscard) || !player.Hand.HasGoods(goodsToDiscard))
            throw new InvalidMoveException(ErrorCode.InsufficientResources, "Player does not possess the specified cards to discard.");

        foreach ((ResourceType res, int qty) in rawToDiscard)
        {
            if (qty > 0) player.PayRaw(res, qty, state.Bank);
        }

        foreach ((GoodsType goods, int qty) in goodsToDiscard)
        {
            if (qty > 0) player.PayGoods(goods, qty, state.Bank);
        }

        state.TurnState.MarkCompleted(player.Id);

        var events = new List<GameEvent>
        {
            state.CreateEvent(
                EventCode.CardsDiscarded,
                EventVisibility.Public,
                player.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["count"] = submitted.ToString()
                })
        };

        if (state.TurnState.IsPhaseReady())
        {
            TimeoutAndAbandonHandler.CompleteNuocLonDiscardIfReady(state, events);
        }

        return events;
    }

    private static IReadOnlyList<GameEvent> HandleMoveNuocLon(GameState state, MoveNuocLonAction action)
    {
        if (state.TurnState.Phase != TurnPhase.NuocLonMove)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "MoveNuocLon is only valid in NuocLonMove phase.");

        Player current = state.GetCurrentPlayer();
        if (current.Id != action.PlayerId)
            throw new InvalidMoveException(ErrorCode.NotYourTurn, $"It is {current.Id}'s turn to move NuocLon.");

        Tile destination = state.Board.MoveNuocLon(action.TargetTileId);
        var events = new List<GameEvent>
        {
            state.CreateEvent(
                EventCode.NuocLonMoved,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["tileId"] = destination.TileId
                })
        };

        // GDD Section 7: Alluvial bonus (1 raw resource matching flooded tile, except DongHoang)
        ResourceType? alluvial = destination.ProducedResource;
        if (alluvial.HasValue && state.Bank.HasEnoughRaw(alluvial.Value, 1))
        {
            current.ReceiveRaw(alluvial.Value, 1, state.Bank);
            events.Add(state.CreateEvent(
                EventCode.AlluvialBonusGranted,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["resource"] = alluvial.Value.ToString(),
                    ["amount"] = "1"
                }));
        }

        state.TurnState.TransitionTo(TurnPhase.Trade);
        events.Add(state.CreateEvent(
            EventCode.PhaseChanged,
            EventVisibility.Public,
            current.Id,
            publicPayload: new Dictionary<string, string> { ["phase"] = nameof(TurnPhase.Trade) }));

        return events;
    }
}
