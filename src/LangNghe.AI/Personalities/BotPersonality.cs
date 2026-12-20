using LangNghe.Core.Common;

namespace LangNghe.AI.Personalities;

/// <summary>
/// Encapsulates the 5 GDD Section 14.3 bot personalities with distinct heuristic weight profiles
/// tied to each asymmetric Clan.
/// </summary>
public sealed record BotPersonality(
    string CodeName,
    string DisplayName,
    ClanId ClanId,
    double NhaWeight,
    double DinhWeight,
    double RoadWeight,
    double BoatWeight,
    double XuongNgheWeight,
    double CraftWeight,
    double DikeWeight,
    double HuongUocWeight,
    double HoiLangWeight,
    double TradeWillingness,
    double MarketTradeWeight,
    double LuxuryHoldWeight,
    IReadOnlyDictionary<ResourceType, double> ResourceBias,
    IReadOnlyDictionary<GoodsType, double> GoodsBias)
{
    public static BotPersonality BacTu { get; } = new(
        CodeName: "BacTu",
        DisplayName: "Bac Tu",
        ClanId: ClanId.LyTruong,
        NhaWeight: 1.45,
        DinhWeight: 1.50,
        RoadWeight: 1.10,
        BoatWeight: 1.10,
        XuongNgheWeight: 1.35,
        CraftWeight: 1.35,
        DikeWeight: 1.20,
        HuongUocWeight: 1.25,
        HoiLangWeight: 2.15,
        TradeWillingness: 1.05,
        MarketTradeWeight: 1.10,
        LuxuryHoldWeight: 1.25,
        ResourceBias: new Dictionary<ResourceType, double>
        {
            [ResourceType.Lua] = 1.20,
            [ResourceType.Tre] = 1.15,
            [ResourceType.Gom] = 1.25,
            [ResourceType.To] = 1.08,
            [ResourceType.Ca] = 1.05
        },
        GoodsBias: new Dictionary<GoodsType, double>
        {
            [GoodsType.LuaSilk] = 1.10,
            [GoodsType.GomMen] = 1.10,
            [GoodsType.Mam] = 1.08
        });

    public static BotPersonality CoBa { get; } = new(
        CodeName: "CoBa",
        DisplayName: "Co Ba",
        ClanId: ClanId.ThuongLai,
        NhaWeight: 1.75,
        DinhWeight: 1.85,
        RoadWeight: 1.00,
        BoatWeight: 0.95,
        XuongNgheWeight: 1.75,
        CraftWeight: 1.70,
        DikeWeight: 0.90,
        HuongUocWeight: 1.20,
        HoiLangWeight: 1.60,
        TradeWillingness: 1.65,
        MarketTradeWeight: 2.10,
        LuxuryHoldWeight: 1.55,
        ResourceBias: new Dictionary<ResourceType, double>
        {
            [ResourceType.Lua] = 1.28,
            [ResourceType.Tre] = 1.22,
            [ResourceType.Gom] = 1.32,
            [ResourceType.To] = 1.22,
            [ResourceType.Ca] = 1.10
        },
        GoodsBias: new Dictionary<GoodsType, double>
        {
            [GoodsType.LuaSilk] = 1.20,
            [GoodsType.GomMen] = 1.25,
            [GoodsType.Mam] = 1.10
        });

    public static BotPersonality ChuNam { get; } = new(
        CodeName: "ChuNam",
        DisplayName: "Chu Nam",
        ClanId: ClanId.ThoCa,
        NhaWeight: 0.95,
        DinhWeight: 0.95,
        RoadWeight: 1.35,
        BoatWeight: 1.15,
        XuongNgheWeight: 1.25,
        CraftWeight: 1.20,
        DikeWeight: 1.50,
        HuongUocWeight: 1.15,
        HoiLangWeight: 1.05,
        TradeWillingness: 1.05,
        MarketTradeWeight: 0.95,
        LuxuryHoldWeight: 1.05,
        ResourceBias: new Dictionary<ResourceType, double>
        {
            [ResourceType.Lua] = 1.00,
            [ResourceType.Tre] = 1.25,
            [ResourceType.Gom] = 1.05,
            [ResourceType.To] = 1.15,
            [ResourceType.Ca] = 1.15
        },
        GoodsBias: new Dictionary<GoodsType, double>
        {
            [GoodsType.LuaSilk] = 1.15,
            [GoodsType.GomMen] = 1.30,
            [GoodsType.Mam] = 1.10
        });

    public static BotPersonality CauSau { get; } = new(
        CodeName: "CauSau",
        DisplayName: "Cau Sau",
        ClanId: ClanId.ChaiLuoi,
        NhaWeight: 1.75,
        DinhWeight: 1.85,
        RoadWeight: 0.95,
        BoatWeight: 1.25,
        XuongNgheWeight: 1.85,
        CraftWeight: 1.85,
        DikeWeight: 0.95,
        HuongUocWeight: 1.25,
        HoiLangWeight: 1.65,
        TradeWillingness: 1.15,
        MarketTradeWeight: 1.35,
        LuxuryHoldWeight: 1.65,
        ResourceBias: new Dictionary<ResourceType, double>
        {
            [ResourceType.Lua] = 1.28,
            [ResourceType.Tre] = 1.22,
            [ResourceType.Gom] = 1.35,
            [ResourceType.To] = 1.20,
            [ResourceType.Ca] = 1.20
        },
        GoodsBias: new Dictionary<GoodsType, double>
        {
            [GoodsType.LuaSilk] = 1.15,
            [GoodsType.GomMen] = 1.20,
            [GoodsType.Mam] = 1.75
        });

    public static BotPersonality DiBay { get; } = new(
        CodeName: "DiBay",
        DisplayName: "Di Bay",
        ClanId: ClanId.TamTang,
        NhaWeight: 1.00,
        DinhWeight: 1.02,
        RoadWeight: 1.25,
        BoatWeight: 1.15,
        XuongNgheWeight: 1.25,
        CraftWeight: 1.30,
        DikeWeight: 1.35,
        HuongUocWeight: 1.15,
        HoiLangWeight: 1.08,
        TradeWillingness: 1.05,
        MarketTradeWeight: 0.95,
        LuxuryHoldWeight: 1.45,
        ResourceBias: new Dictionary<ResourceType, double>
        {
            [ResourceType.Lua] = 1.00,
            [ResourceType.Tre] = 1.20,
            [ResourceType.Gom] = 1.00,
            [ResourceType.To] = 1.38,
            [ResourceType.Ca] = 1.10
        },
        GoodsBias: new Dictionary<GoodsType, double>
        {
            [GoodsType.LuaSilk] = 1.65,
            [GoodsType.GomMen] = 1.10,
            [GoodsType.Mam] = 1.00
        });

    public static IReadOnlyList<BotPersonality> All { get; } = [BacTu, CoBa, ChuNam, CauSau, DiBay];

    public static BotPersonality ForClan(ClanId clanId) => clanId switch
    {
        ClanId.LyTruong => BacTu,
        ClanId.ThuongLai => CoBa,
        ClanId.ThoCa => ChuNam,
        ClanId.ChaiLuoi => CauSau,
        ClanId.TamTang => DiBay,
        _ => throw new ArgumentOutOfRangeException(nameof(clanId), clanId, null)
    };
}
