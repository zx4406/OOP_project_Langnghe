using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine.Handlers;

/// <summary>
/// Handles PlayHuongUocAction polymorphically via HuongUocCard.CanPlay() and HuongUocCard.Apply().
/// Adding new HuongUoc cards requires zero edits here (Live OCP).
/// </summary>
public sealed class CardPlayHandler : IActionHandler
{
    public IReadOnlyCollection<Type> SupportedActionTypes { get; } = [typeof(PlayHuongUocAction)];

    public IReadOnlyList<GameEvent> Handle(GameState state, GameAction action)
    {
        var playAction = (PlayHuongUocAction)action;

        if (state.TurnState.Phase is not (TurnPhase.RollDice or TurnPhase.Trade or TurnPhase.BuildAndAction))
        {
            throw new InvalidMoveException(ErrorCode.InvalidPhase,
                $"Cannot play HuongUoc cards during {state.TurnState.Phase} phase.");
        }

        Player current = state.GetCurrentPlayer();
        if (current.Id != playAction.PlayerId)
        {
            throw new InvalidMoveException(ErrorCode.NotYourTurn,
                $"Only active player {current.Id} may play HuongUoc cards.");
        }

        HuongUocHandEntry? entry = current.Hand.FindHuongUoc(playAction.CardInstanceId);
        if (entry is null)
        {
            throw new InvalidMoveException(ErrorCode.CardNotFound,
                $"HuongUoc card {playAction.CardInstanceId} is not in player {current.Id}'s hand.");
        }

        HuongUocCard card = entry.Card;

        // GDD Section 8: Max 1 non-VP card per turn, and cannot play a non-VP card drawn on the same turn
        if (!card.IsHiddenVpCard)
        {
            if (current.HuongUocPlayedThisTurn)
            {
                throw new InvalidMoveException(ErrorCode.HuongUocAlreadyPlayedThisTurn,
                    "Only one non-VP HuongUoc card may be played per turn.");
            }

            if (entry.DrawnOnTurnNumber == state.TurnState.TurnNumber)
            {
                throw new InvalidMoveException(ErrorCode.CardDrawnThisTurn,
                    "Cannot play a HuongUoc card on the same turn it was drawn.");
            }
        }

        if (!card.CanPlay(state, current, playAction, out ErrorCode errorCode, out string errorMessage))
        {
            throw new InvalidMoveException(errorCode, errorMessage);
        }

        var events = new List<GameEvent>();
        if (!card.IsHiddenVpCard)
        {
            current.Hand.RemoveHuongUoc(playAction.CardInstanceId);
            current.MarkHuongUocPlayedThisTurn();
            events.Add(state.CreateEvent(
                EventCode.HuongUocPlayed,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["card"] = card.CardKey
                }));
        }

        events.AddRange(card.Apply(state, current, playAction));
        return events;
    }
}
