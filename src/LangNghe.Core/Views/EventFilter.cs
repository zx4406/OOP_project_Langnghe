using LangNghe.Core.Common;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Views;

/// <summary>
/// Filters GameEvents according to EventVisibility so private card draws
/// and hidden details are never leaked to opponents (GDD Section 16.5).
/// </summary>
public sealed class EventFilter
{
    public GameEvent? FilterForPlayer(GameEvent gameEvent, string viewerPlayerId)
    {
        ArgumentNullException.ThrowIfNull(gameEvent);
        ArgumentException.ThrowIfNullOrWhiteSpace(viewerPlayerId);

        bool isRecipient = gameEvent.TargetPlayerId == viewerPlayerId ||
                           gameEvent.ActorPlayerId == viewerPlayerId;

        return gameEvent.Visibility switch
        {
            EventVisibility.Public => gameEvent with { PrivatePayload = null },
            EventVisibility.PrivateToPlayer => isRecipient ? gameEvent : null,
            EventVisibility.PublicWithPrivateDetail => isRecipient
                ? gameEvent
                : gameEvent with { PrivatePayload = null },
            _ => gameEvent with { PrivatePayload = null }
        };
    }

    public IReadOnlyList<GameEvent> FilterManyForPlayer(IEnumerable<GameEvent> events, string viewerPlayerId)
    {
        ArgumentNullException.ThrowIfNull(events);
        var filtered = new List<GameEvent>();
        foreach (GameEvent ev in events)
        {
            GameEvent? visible = FilterForPlayer(ev, viewerPlayerId);
            if (visible is not null)
            {
                filtered.Add(visible);
            }
        }

        return filtered;
    }
}
