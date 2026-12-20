using LangNghe.Core.Common;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Cards.HoiLang;

public sealed class LangMamCard : HoiLangCard
{
    public LangMamCard() : base(HoiLangType.LangMam) { }

    public override bool StealAllowed => false;
    public override int Threshold => 3;

    public override int GetMetric(GameState state, Player player) => player.TotalMamCrafted;

    public override Card Clone() => new LangMamCard();
}
