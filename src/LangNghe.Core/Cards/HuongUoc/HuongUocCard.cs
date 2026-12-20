using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Cards.HuongUoc;

/// <summary>
/// Template Method base class for all HuongUoc cards.
/// New cards can be added by subclassing and registering in HuongUocFactory without modifying GameEngine or Deck.
/// </summary>
public abstract class HuongUocCard : Card
{
    public HuongUocType Type { get; }
    public virtual bool IsHiddenVpCard => false;
    public virtual int HiddenVictoryPoints => 0;

    protected HuongUocCard(HuongUocType type, string? customKey = null)
        : base(string.IsNullOrWhiteSpace(customKey) ? type.ToString() : customKey)
    {
        Type = type;
    }

    /// <summary>
    /// Validates card-specific preconditions beyond common turn-phase & once-per-turn rules.
    /// </summary>
    public abstract bool CanPlay(GameState state, Player player, PlayHuongUocAction action, out ErrorCode errorCode, out string errorMessage);

    /// <summary>
    /// Executes the card effect on the domain state and returns emitted GameEvents.
    /// </summary>
    public abstract IReadOnlyList<GameEvent> Apply(GameState state, Player player, PlayHuongUocAction action);
}
