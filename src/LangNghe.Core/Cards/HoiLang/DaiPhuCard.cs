using LangNghe.Core.Common;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Cards.HoiLang;

public sealed class DaiPhuCard : HoiLangCard
{
    public DaiPhuCard() : base(HoiLangType.DaiPhu) { }

    public override bool StealAllowed => false;
    public override int Threshold => 3;

    public override int GetMetric(GameState state, Player player)
    {
        int distinct = 0;
        if (player.Hand.GetGoods(GoodsType.LuaSilk) >= 1) distinct++;
        if (player.Hand.GetGoods(GoodsType.GomMen) >= 1) distinct++;
        if (player.Hand.GetGoods(GoodsType.Mam) >= 1) distinct++;
        return distinct;
    }

    public override Card Clone() => new DaiPhuCard();
}
