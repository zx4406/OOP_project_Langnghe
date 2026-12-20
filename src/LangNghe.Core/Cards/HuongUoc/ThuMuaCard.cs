using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Cards.HuongUoc;

public sealed class ThuMuaCard : HuongUocCard
{
    public ThuMuaCard() : base(HuongUocType.ThuMua) { }

    public override bool CanPlay(GameState state, Player player, PlayHuongUocAction action, out ErrorCode errorCode, out string errorMessage)
    {
        if (action.ChosenResources is null || action.ChosenResources.Count != 1)
        {
            errorCode = ErrorCode.InvalidAction;
            errorMessage = "ThuMua requires exactly 1 ChosenResource.";
            return false;
        }

        errorCode = default;
        errorMessage = string.Empty;
        return true;
    }

    public override IReadOnlyList<GameEvent> Apply(GameState state, Player player, PlayHuongUocAction action)
    {
        ResourceType targetResource = action.ChosenResources![0];
        int totalCollected = 0;

        foreach (Player other in state.Players)
        {
            if (other.Id == player.Id || other.IsAbandoned)
            {
                continue;
            }

            int take = Math.Min(2, other.Hand.GetRaw(targetResource));
            if (take > 0)
            {
                other.Hand.RemoveRaw(targetResource, take);
                player.Hand.AddRaw(targetResource, take);
                totalCollected += take;
            }
        }

        return
        [
            state.CreateEvent(
                EventCode.ResourcesProduced,
                EventVisibility.Public,
                player.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["source"] = nameof(HuongUocType.ThuMua),
                    ["resource"] = targetResource.ToString(),
                    ["totalCollected"] = totalCollected.ToString()
                })
        ];
    }

    public override Card Clone() => new ThuMuaCard();
}
