using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Cards.HuongUoc;

public sealed class GiupNhauCard : HuongUocCard
{
    public GiupNhauCard() : base(HuongUocType.GiupNhau) { }

    public override bool CanPlay(GameState state, Player player, PlayHuongUocAction action, out ErrorCode errorCode, out string errorMessage)
    {
        if (action.ChosenResources is null || action.ChosenResources.Count != 2)
        {
            errorCode = ErrorCode.InvalidAction;
            errorMessage = "GiupNhau requires exactly 2 ChosenResources for the acting player.";
            return false;
        }

        // Check bank can cover the acting player's 2 chosen resources
        var needed = action.ChosenResources.GroupBy(r => r).ToDictionary(g => g.Key, g => g.Count());
        foreach ((ResourceType res, int qty) in needed)
        {
            if (!state.Bank.HasEnoughRaw(res, qty))
            {
                errorCode = ErrorCode.InsufficientBankSupply;
                errorMessage = $"Bank does not have {qty} {res} for GiupNhau.";
                return false;
            }
        }

        errorCode = default;
        errorMessage = string.Empty;
        return true;
    }

    public override IReadOnlyList<GameEvent> Apply(GameState state, Player player, PlayHuongUocAction action)
    {
        var events = new List<GameEvent>();

        // Acting player receives 2 chosen raw resources
        foreach (ResourceType res in action.ChosenResources!)
        {
            if (state.Bank.HasEnoughRaw(res, 1))
            {
                player.ReceiveRaw(res, 1, state.Bank);
            }
        }

        events.Add(state.CreateEvent(
            EventCode.ResourcesProduced,
            EventVisibility.Public,
            player.Id,
            publicPayload: new Dictionary<string, string>
            {
                ["source"] = nameof(HuongUocType.GiupNhau),
                ["resources"] = string.Join(",", action.ChosenResources)
            }));

        // Each other non-abandoned player receives 1 raw resource of choice from Bank
        foreach (Player other in state.Players)
        {
            if (other.Id == player.Id || other.IsAbandoned)
            {
                continue;
            }

            ResourceType? chosen = null;
            if (action.OtherPlayerResources is not null &&
                action.OtherPlayerResources.TryGetValue(other.Id, out ResourceType specified) &&
                state.Bank.HasEnoughRaw(specified, 1))
            {
                chosen = specified;
            }
            else
            {
                foreach (ResourceType fallback in Enum.GetValues<ResourceType>())
                {
                    if (state.Bank.HasEnoughRaw(fallback, 1))
                    {
                        chosen = fallback;
                        break;
                    }
                }
            }

            if (chosen.HasValue)
            {
                other.ReceiveRaw(chosen.Value, 1, state.Bank);
                events.Add(state.CreateEvent(
                    EventCode.ResourcesProduced,
                    EventVisibility.Public,
                    other.Id,
                    publicPayload: new Dictionary<string, string>
                    {
                        ["source"] = nameof(HuongUocType.GiupNhau),
                        ["resources"] = chosen.Value.ToString()
                    }));
            }
        }

        return events;
    }

    public override Card Clone() => new GiupNhauCard();
}
