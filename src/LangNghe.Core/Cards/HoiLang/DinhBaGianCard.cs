using LangNghe.Core.Common;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Cards.HoiLang;

public sealed class DinhBaGianCard : HoiLangCard
{
    public DinhBaGianCard() : base(HoiLangType.DinhBaGian) { }

    public override bool StealAllowed => false;
    public override int Threshold => 3;

    public override int GetMetric(GameState state, Player player) =>
        state.Board.GetBuildingsOwnedBy(player.Id).Sum(b => b.DinhCountContribution);

    public override Card Clone() => new DinhBaGianCard();
}
