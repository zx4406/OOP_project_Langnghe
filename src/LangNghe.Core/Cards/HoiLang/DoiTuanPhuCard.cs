using LangNghe.Core.Common;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Cards.HoiLang;

public sealed class DoiTuanPhuCard : HoiLangCard
{
    public DoiTuanPhuCard() : base(HoiLangType.DoiTuanPhu) { }

    public override bool StealAllowed => true;
    public override int Threshold => 3;

    public override int GetMetric(GameState state, Player player) => player.TuanPhuPlayed;

    public override bool IsAchieved(GameState state, Player player) =>
        !player.IsAbandoned && player.TuanPhuPlayed >= state.Config.MinTuanPhuForHoiLang;

    public override string FormatProgress(GameState state, Player player) =>
        $"{player.TuanPhuPlayed}/{state.Config.MinTuanPhuForHoiLang}";

    public override Card Clone() => new DoiTuanPhuCard();
}
