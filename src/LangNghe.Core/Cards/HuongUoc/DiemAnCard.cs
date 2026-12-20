using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Cards.HuongUoc;

/// <summary>
/// Shared hidden victory-point HuongUoc card representing BiaTienSi, VanChi, and MieuTho (1 VP each).
/// </summary>
public sealed class DiemAnCard : HuongUocCard
{
    public DiemAnCard(HuongUocType type)
        : base(ValidateType(type))
    {
    }

    public override bool IsHiddenVpCard => true;
    public override int HiddenVictoryPoints => 1;

    public override bool CanPlay(GameState state, Player player, PlayHuongUocAction action, out ErrorCode errorCode, out string errorMessage)
    {
        HuongUocHandEntry? entry = player.Hand.FindHuongUoc(action.CardInstanceId);
        if (entry is not null && entry.IsRevealed)
        {
            errorCode = ErrorCode.InvalidAction;
            errorMessage = "Hidden VP card has already been revealed.";
            return false;
        }

        errorCode = default;
        errorMessage = string.Empty;
        return true;
    }

    public override IReadOnlyList<GameEvent> Apply(GameState state, Player player, PlayHuongUocAction action)
    {
        HuongUocHandEntry? entry = player.Hand.FindHuongUoc(action.CardInstanceId);
        entry?.Reveal();

        return
        [
            state.CreateEvent(
                EventCode.HuongUocPlayed,
                EventVisibility.Public,
                player.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["card"] = Type.ToString(),
                    ["revealedVp"] = HiddenVictoryPoints.ToString()
                })
        ];
    }

    public override Card Clone() => new DiemAnCard(Type);

    private static HuongUocType ValidateType(HuongUocType type)
    {
        if (!type.IsHiddenVpCard())
        {
            throw new ArgumentException($"HuongUocType {type} is not a hidden VP card.", nameof(type));
        }

        return type;
    }
}
