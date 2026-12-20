using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine.Handlers;

/// <summary>
/// Handles P2P trade proposals/responses, Bank market trades (4:1 or 3:1), and Luxury goods trades (1:3).
/// </summary>
public sealed class MarketAndTradeHandler : IActionHandler
{
    private readonly Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>> _dispatch;

    public MarketAndTradeHandler()
    {
        _dispatch = new Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>>
        {
            [typeof(ProposeTradeAction)] = (s, a) => HandleProposeTrade(s, (ProposeTradeAction)a),
            [typeof(RespondTradeAction)] = (s, a) => HandleRespondTrade(s, (RespondTradeAction)a),
            [typeof(BankTradeAction)] = (s, a) => HandleBankTrade(s, (BankTradeAction)a),
            [typeof(LuxuryTradeAction)] = (s, a) => HandleLuxuryTrade(s, (LuxuryTradeAction)a)
        };
    }

    public IReadOnlyCollection<Type> SupportedActionTypes => _dispatch.Keys;

    public IReadOnlyList<GameEvent> Handle(GameState state, GameAction action) =>
        _dispatch[action.GetType()](state, action);

    private static IReadOnlyList<GameEvent> HandleProposeTrade(GameState state, ProposeTradeAction action)
    {
        bool isFreeTrade = state.TurnState.Phase == TurnPhase.ChoPhienFreeTrade;
        if (state.TurnState.Phase != TurnPhase.Trade && !isFreeTrade)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "Trading is only allowed in Trade or ChoPhienFreeTrade phase.");

        Player proposer = state.GetPlayer(action.PlayerId);
        if (proposer.IsAbandoned || proposer.Presence == PlayerPresence.TemporarilyAway)
            throw new InvalidMoveException(ErrorCode.InvalidTrade, "Away or abandoned players cannot propose trades.");

        // GDD Section 6: During normal Trade phase, only active turn player may initiate trades
        if (!isFreeTrade && state.GetCurrentPlayer().Id != proposer.Id)
            throw new InvalidMoveException(ErrorCode.NotYourTurn, "Only the active turn player may propose trades during Trade phase.");

        if (isFreeTrade && !state.TurnState.PendingPlayers.Contains(proposer.Id))
            throw new InvalidMoveException(ErrorCode.NotYourTurn, "Player has already ended ChoPhien free trade.");

        if (!string.IsNullOrWhiteSpace(action.TargetPlayerId))
        {
            if (action.TargetPlayerId == proposer.Id)
                throw new InvalidMoveException(ErrorCode.InvalidTrade, "Cannot propose a trade to yourself.");

            Player target = state.GetPlayer(action.TargetPlayerId);
            if (target.IsAbandoned)
                throw new InvalidMoveException(ErrorCode.InvalidTrade, "Cannot trade with an abandoned player.");
        }

        if (!proposer.Hand.HasRaw(action.GiveRaw) || !proposer.Hand.HasGoods(action.GiveGoods))
            throw new InvalidMoveException(ErrorCode.InsufficientResources, "Proposer does not possess the offered cards.");

        string offerId = state.AllocateTradeOfferId();
        var offer = new TradeOffer(
            offerId,
            proposer.Id,
            action.TargetPlayerId,
            action.GiveRaw,
            action.GiveGoods,
            action.WantRaw,
            action.WantGoods,
            state.TurnState.TurnNumber);

        state.AddTradeOffer(offer);

        return
        [
            state.CreateEvent(
                EventCode.TradeProposed,
                EventVisibility.Public,
                proposer.Id,
                targetPlayerId: action.TargetPlayerId,
                publicPayload: new Dictionary<string, string>
                {
                    ["offerId"] = offer.Id
                })
        ];
    }

    private static IReadOnlyList<GameEvent> HandleRespondTrade(GameState state, RespondTradeAction action)
    {
        bool isFreeTrade = state.TurnState.Phase == TurnPhase.ChoPhienFreeTrade;
        if (state.TurnState.Phase != TurnPhase.Trade && !isFreeTrade)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "Responding to trades is only allowed in Trade or ChoPhienFreeTrade.");

        TradeOffer offer = state.GetTradeOffer(action.OfferId);
        if (offer.Status != TradeOfferStatus.Pending)
            throw new InvalidMoveException(ErrorCode.TradeNotPending, $"Trade offer {offer.Id} is not pending.");

        Player responder = state.GetPlayer(action.PlayerId);
        if (responder.IsAbandoned || responder.Presence == PlayerPresence.TemporarilyAway)
            throw new InvalidMoveException(ErrorCode.InvalidTrade, "Away or abandoned players cannot respond to trades.");

        if (responder.Id == offer.FromPlayerId)
        {
            if (action.Accept)
            {
                throw new InvalidMoveException(ErrorCode.InvalidTrade, "Proposer cannot accept their own trade offer.");
            }

            offer.Cancel();
            return
            [
                state.CreateEvent(
                    EventCode.TradeCancelled,
                    EventVisibility.Public,
                    responder.Id,
                    publicPayload: new Dictionary<string, string> { ["offerId"] = offer.Id })
            ];
        }

        if (!string.IsNullOrWhiteSpace(offer.ToPlayerId) && offer.ToPlayerId != responder.Id)
            throw new InvalidMoveException(ErrorCode.InvalidTrade, "This trade offer was directed to a different player.");

        if (!action.Accept)
        {
            offer.RecordDecline(responder.Id);

            // Targeted offer declines immediately; open table offer declines once all eligible active non-proposers decline
            if (!string.IsNullOrWhiteSpace(offer.ToPlayerId))
            {
                offer.Decline();
            }
            else
            {
                bool allEligibleDeclined = state.Players
                    .Where(p => p.Id != offer.FromPlayerId && p.IsActiveForTurn)
                    .All(p => offer.HasDeclined(p.Id));
                if (allEligibleDeclined)
                {
                    offer.Decline();
                }
            }

            return
            [
                state.CreateEvent(
                    EventCode.TradeDeclined,
                    EventVisibility.Public,
                    responder.Id,
                    targetPlayerId: offer.FromPlayerId,
                    publicPayload: new Dictionary<string, string> { ["offerId"] = offer.Id })
            ];
        }

        Player proposer = state.GetPlayer(offer.FromPlayerId);
        if (!proposer.Hand.HasRaw(offer.GiveRaw) || !proposer.Hand.HasGoods(offer.GiveGoods))
            throw new InvalidMoveException(ErrorCode.InsufficientResources, "Proposer no longer holds the offered cards.");

        if (!responder.Hand.HasRaw(offer.WantRaw) || !responder.Hand.HasGoods(offer.WantGoods))
            throw new InvalidMoveException(ErrorCode.InsufficientResources, "Responder does not hold the requested cards.");

        // Execute atomic swap between hands (Bank conservation preserved!)
        foreach ((ResourceType res, int qty) in offer.GiveRaw)
        {
            proposer.Hand.RemoveRaw(res, qty);
            responder.Hand.AddRaw(res, qty);
        }

        foreach ((GoodsType g, int qty) in offer.GiveGoods)
        {
            proposer.Hand.RemoveGoods(g, qty);
            responder.Hand.AddGoods(g, qty);
        }

        foreach ((ResourceType res, int qty) in offer.WantRaw)
        {
            responder.Hand.RemoveRaw(res, qty);
            proposer.Hand.AddRaw(res, qty);
        }

        foreach ((GoodsType g, int qty) in offer.WantGoods)
        {
            responder.Hand.RemoveGoods(g, qty);
            proposer.Hand.AddGoods(g, qty);
        }

        offer.Accept();

        return
        [
            state.CreateEvent(
                EventCode.TradeAccepted,
                EventVisibility.Public,
                responder.Id,
                targetPlayerId: proposer.Id,
                publicPayload: new Dictionary<string, string> { ["offerId"] = offer.Id })
        ];
    }

    private static IReadOnlyList<GameEvent> HandleBankTrade(GameState state, BankTradeAction action)
    {
        if (state.TurnState.Phase != TurnPhase.Trade)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "BankTrade is only valid during Trade phase.");

        Player current = state.GetCurrentPlayer();
        if (current.Id != action.PlayerId)
            throw new InvalidMoveException(ErrorCode.NotYourTurn, "Only the active player may trade with the Market.");

        if (action.GiveResource == action.ReceiveResource)
            throw new InvalidMoveException(ErrorCode.InvalidTrade, "GiveResource and ReceiveResource must differ.");

        bool hasChoLang = state.Board.PlayerHasDinhBenefit(current.Id, DinhBenefit.ChoLang);
        int ratio = current.Clan.GetMarketTradeRatio(state.Config, hasChoLang);

        if (current.Hand.GetRaw(action.GiveResource) < ratio)
        {
            throw new InvalidMoveException(ErrorCode.InsufficientResources,
                $"Need {ratio} {action.GiveResource} for Market trade.");
        }

        if (!state.Bank.HasEnoughRaw(action.ReceiveResource, 1))
        {
            throw new InvalidMoveException(ErrorCode.InsufficientBankSupply,
                $"Bank is out of {action.ReceiveResource}.");
        }

        current.PayRaw(action.GiveResource, ratio, state.Bank);
        current.ReceiveRaw(action.ReceiveResource, 1, state.Bank);

        return
        [
            state.CreateEvent(
                EventCode.BankTraded,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["give"] = action.GiveResource.ToString(),
                    ["giveAmount"] = ratio.ToString(),
                    ["receive"] = action.ReceiveResource.ToString(),
                    ["receiveAmount"] = "1"
                })
        ];
    }

    private static IReadOnlyList<GameEvent> HandleLuxuryTrade(GameState state, LuxuryTradeAction action)
    {
        if (state.TurnState.Phase != TurnPhase.Trade)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "LuxuryTrade is only valid during Trade phase.");

        Player current = state.GetCurrentPlayer();
        if (current.Id != action.PlayerId)
            throw new InvalidMoveException(ErrorCode.NotYourTurn, "Only the active player may trade luxury goods at the Market.");

        if (current.Hand.GetGoods(action.GiveGoods) < 1)
            throw new InvalidMoveException(ErrorCode.InsufficientResources, $"Player does not hold {action.GiveGoods}.");

        if (action.ReceiveResources is null ||
            action.ReceiveResources.Values.Any(v => v < 0) ||
            action.ReceiveResources.Values.Sum() != state.Config.GoodsMarketValue)
        {
            throw new InvalidMoveException(ErrorCode.InvalidTrade,
                $"Luxury market trade must request exactly {state.Config.GoodsMarketValue} raw resources.");
        }

        foreach ((ResourceType res, int qty) in action.ReceiveResources)
        {
            if (qty > 0 && !state.Bank.HasEnoughRaw(res, qty))
            {
                throw new InvalidMoveException(ErrorCode.InsufficientBankSupply, $"Bank does not have {qty} {res}.");
            }
        }

        current.PayGoods(action.GiveGoods, 1, state.Bank);
        foreach ((ResourceType res, int qty) in action.ReceiveResources)
        {
            if (qty > 0) current.ReceiveRaw(res, qty, state.Bank);
        }

        return
        [
            state.CreateEvent(
                EventCode.LuxuryTraded,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["giveGoods"] = action.GiveGoods.ToString(),
                    ["receivedCount"] = state.Config.GoodsMarketValue.ToString()
                })
        ];
    }
}
