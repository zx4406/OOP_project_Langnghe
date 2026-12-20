using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Cards.HuongUoc;

public sealed class KhuyenHocCard : HuongUocCard
{
    public KhuyenHocCard() : base(HuongUocType.KhuyenHoc) { }

    public override bool CanPlay(GameState state, Player player, PlayHuongUocAction action, out ErrorCode errorCode, out string errorMessage)
    {
        if (state.HuongUocDeck.IsEmpty)
        {
            errorCode = ErrorCode.HuongUocDeckEmpty;
            errorMessage = "HuongUoc deck is empty.";
            return false;
        }

        errorCode = default;
        errorMessage = string.Empty;
        return true;
    }

    public override IReadOnlyList<GameEvent> Apply(GameState state, Player player, PlayHuongUocAction action)
    {
        var drawnTypes = new List<string>();
        int toDraw = Math.Min(2, state.HuongUocDeck.Count);

        for (int i = 0; i < toDraw; i++)
        {
            HuongUocCard drawn = state.HuongUocDeck.Draw();
            string instanceId = state.AllocateCardInstanceId();
            player.Hand.AddHuongUoc(new HuongUocHandEntry(instanceId, drawn, state.TurnState.TurnNumber));
            drawnTypes.Add(drawn.CardKey);
        }

        return
        [
            state.CreateEvent(
                EventCode.HuongUocBought,
                EventVisibility.PublicWithPrivateDetail,
                player.Id,
                targetPlayerId: player.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["source"] = nameof(HuongUocType.KhuyenHoc),
                    ["count"] = toDraw.ToString()
                },
                privatePayload: new Dictionary<string, string>
                {
                    ["cards"] = string.Join(",", drawnTypes)
                })
        ];
    }

    public override Card Clone() => new KhuyenHocCard();
}
