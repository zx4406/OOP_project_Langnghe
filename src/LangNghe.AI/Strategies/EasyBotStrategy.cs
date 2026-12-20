using LangNghe.AI.Personalities;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;

namespace LangNghe.AI.Strategies;

/// <summary>
/// Easy difficulty Bot AI (GDD Section 14.2):
/// Chooses randomly among legal actions while preferring affordable builds,
/// rarely trades at the market, and rarely plays HuongUoc cards.
/// </summary>
public sealed class EasyBotStrategy : BotStrategyBase
{
    private static readonly HashSet<Type> BuildActionTypes =
    [
        typeof(BuildNhaAction),
        typeof(UpgradeDinhAction),
        typeof(AttachXuongNgheAction),
        typeof(CraftGoodsAction),
        typeof(BuildBoatAction),
        typeof(BuildRoadAction),
        typeof(BuildDikeAction),
        typeof(BuyHuongUocAction)
    ];

    private static readonly HashSet<Type> MarketTradeTypes =
    [
        typeof(BankTradeAction),
        typeof(LuxuryTradeAction),
        typeof(ChoPhienMarketTradeAction)
    ];

    public EasyBotStrategy(BotPersonality personality)
        : base(personality)
    {
    }

    public override string DifficultyKey => "Easy";

    public override GameAction ChooseAction(PlayerView view, IRng rng)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(rng);

        IReadOnlyList<GameAction> legal = view.LegalActions;
        if (legal.Count == 0)
        {
            throw new InvalidMoveException(ErrorCode.InvalidAction,
                $"EasyBot ({view.ViewerPlayerId}) has no legal actions in phase {view.PublicState.Phase}.");
        }

        if (legal.Count == 1)
        {
            return legal[0];
        }

        // Trade response: accept randomly with low bias, still respecting GDD 14.2 >= 8 VP decline
        var tradeResponses = legal.OfType<RespondTradeAction>().ToList();
        if (tradeResponses.Count > 0)
        {
            RespondTradeAction? accept = tradeResponses.FirstOrDefault(r => r.Accept);
            if (accept is not null)
            {
                PublicTradeOfferView? offer = view.PublicState.TradeOffers.FirstOrDefault(o => o.Id == accept.OfferId);
                if (offer is not null && ShouldAcceptTradeOffer(view, offer, Personality) && rng.Next(100) < 40)
                {
                    return accept;
                }
            }

            return tradeResponses.First(r => !r.Accept);
        }

        // Prefer affordable builds randomly when in BuildAndAction
        if (view.PublicState.Phase == TurnPhase.BuildAndAction)
        {
            var buildMoves = legal.Where(a => BuildActionTypes.Contains(a.GetType())).ToList();
            if (buildMoves.Count > 0 && rng.Next(100) < 82)
            {
                return buildMoves[rng.Next(buildMoves.Count)];
            }

            // Rarely plays HuongUoc (18%)
            var cardPlays = legal.Where(a => a.GetType() == typeof(PlayHuongUocAction)).ToList();
            if (cardPlays.Count > 0 && rng.Next(100) < 18)
            {
                return cardPlays[rng.Next(cardPlays.Count)];
            }

            GameAction? endBuild = legal.FirstOrDefault(a => a.GetType() == typeof(EndPhaseAction));
            return endBuild ?? legal[rng.Next(legal.Count)];
        }

        // Rarely trades at Market in Trade / ChoPhienMarket (~15%)
        if (view.PublicState.Phase is TurnPhase.Trade or TurnPhase.ChoPhienMarket)
        {
            var trades = legal.Where(a => MarketTradeTypes.Contains(a.GetType())).ToList();
            if (trades.Count > 0 && rng.Next(100) < 15)
            {
                return trades[rng.Next(trades.Count)];
            }

            GameAction? endTrade = legal.FirstOrDefault(a => a.GetType() == typeof(EndPhaseAction));
            return endTrade ?? legal[rng.Next(legal.Count)];
        }

        // RollDice: prefer rolling over playing HuongUoc most of the time
        if (view.PublicState.Phase == TurnPhase.RollDice)
        {
            GameAction? roll = legal.FirstOrDefault(a => a.GetType() == typeof(RollDiceAction));
            if (roll is not null && rng.Next(100) < 90)
            {
                return roll;
            }
        }

        // Setup, NuocLonMove, etc.: pick random valid action
        return legal[rng.Next(legal.Count)];
    }
}
