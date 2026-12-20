using LangNghe.Core.Common;

namespace LangNghe.Core.Clans;

public sealed class ThuongLaiClan : Clan
{
    public override ClanId Id => ClanId.ThuongLai;

    // 3:1 market trade ratio (does NOT stack with ChoLang Dinh benefit per GDD 6.1 & 10)
    public override int GetMarketTradeRatio(GameConfig config, bool hasChoLangDinh) =>
        config.ReducedMarketRatio;

    public override int GetExtraChoPhienMarketTrades() => 1;
}
