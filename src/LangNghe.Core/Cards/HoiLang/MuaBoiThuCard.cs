using LangNghe.Core.Common;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Cards.HoiLang;

public sealed class MuaBoiThuCard : HoiLangCard
{
    public MuaBoiThuCard() : base(HoiLangType.MuaBoiThu) { }

    public override bool StealAllowed => false;
    public override int Threshold => 5;

    public override int GetMetric(GameState state, Player player) => player.MaxSingleRollProduction;

    public override Card Clone() => new MuaBoiThuCard();
}
