using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Cards.HuongUoc;

public sealed class DongKhoiCard : HuongUocCard
{
    public DongKhoiCard() : base(HuongUocType.DongKhoi) { }

    public override bool CanPlay(GameState state, Player player, PlayHuongUocAction action, out ErrorCode errorCode, out string errorMessage)
    {
        if (action.ChosenResources is null || action.ChosenResources.Count != 2)
        {
            errorCode = ErrorCode.InvalidAction;
            errorMessage = "DongKhoi requires exactly 2 ChosenResources.";
            return false;
        }

        var needed = action.ChosenResources.GroupBy(r => r).ToDictionary(g => g.Key, g => g.Count());
        foreach ((ResourceType res, int qty) in needed)
        {
            if (!state.Bank.HasEnoughRaw(res, qty))
            {
                errorCode = ErrorCode.InsufficientBankSupply;
                errorMessage = $"Bank does not have {qty} {res} for DongKhoi.";
                return false;
            }
        }

        errorCode = default;
        errorMessage = string.Empty;
        return true;
    }

    public override IReadOnlyList<GameEvent> Apply(GameState state, Player player, PlayHuongUocAction action)
    {
        foreach (ResourceType res in action.ChosenResources!)
        {
            player.ReceiveRaw(res, 1, state.Bank);
        }

        return
        [
            state.CreateEvent(
                EventCode.ResourcesProduced,
                EventVisibility.Public,
                player.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["source"] = nameof(HuongUocType.DongKhoi),
                    ["resources"] = string.Join(",", action.ChosenResources)
                })
        ];
    }

    public override Card Clone() => new DongKhoiCard();
}
