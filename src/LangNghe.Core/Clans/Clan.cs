using LangNghe.Core.Common;

namespace LangNghe.Core.Clans;

/// <summary>
/// Strategy base class defining asymmetric Clan perks with default rule implementations.
/// Adding a new Clan only requires subclassing and overriding the relevant virtual hook(s).
/// </summary>
public abstract class Clan
{
    public abstract ClanId Id { get; }

    public virtual int GetHoiLangVictoryPointBonus() => 0;

    public virtual int GetMarketTradeRatio(GameConfig config, bool hasChoLangDinh) =>
        hasChoLangDinh ? config.ReducedMarketRatio : config.DefaultMarketRatio;

    public virtual int GetExtraChoPhienMarketTrades() => 0;

    public virtual IReadOnlyDictionary<ResourceType, int> GetXuongNgheCost(GameConfig config) =>
        config.Costs.XuongNghe;

    public virtual bool IsFishImmuneToSpoilage() => false;

    public virtual bool IsFishImmuneToNuocLonDiscard() => false;

    public virtual int GetSilkCraftBonusTo() => 0;

    public static Clan FromId(ClanId clanId) => clanId switch
    {
        ClanId.LyTruong => new LyTruongClan(),
        ClanId.ThuongLai => new ThuongLaiClan(),
        ClanId.ThoCa => new ThoCaClan(),
        ClanId.ChaiLuoi => new ChaiLuoiClan(),
        ClanId.TamTang => new TamTangClan(),
        _ => throw new ArgumentOutOfRangeException(nameof(clanId), clanId, null)
    };
}
