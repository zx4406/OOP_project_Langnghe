using LangNghe.Core.Common;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Cards.HoiLang;

public sealed class GiuDeCard : HoiLangCard
{
    public GiuDeCard() : base(HoiLangType.GiuDe) { }

    public override bool StealAllowed => false;
    public override int Threshold => 3;

    public override int GetMetric(GameState state, Player player) => player.TotalDikesBuilt;

    public override Card Clone() => new GiuDeCard();
}
