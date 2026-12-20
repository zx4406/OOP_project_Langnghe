using LangNghe.Core.Common;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Cards.HoiLang;

public sealed class XuongLangCard : HoiLangCard
{
    public XuongLangCard() : base(HoiLangType.XuongLang) { }

    public override bool StealAllowed => false;
    public override int Threshold => 3;

    public override int GetMetric(GameState state, Player player) =>
        state.Board.GetBuildingsOwnedBy(player.Id).Count(b => b.HasXuongNghe);

    public override Card Clone() => new XuongLangCard();
}
