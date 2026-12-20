using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Core.Common;

public sealed record TimerConfig(
    int TradeSeconds,
    int BuildSeconds,
    int DiscardSeconds);

public sealed record PlayerStockConfig(
    int Roads,
    int Boats,
    int Nhas,
    int Dinhs,
    int XuongNghes,
    int Dikes)
{
    public int GetInitialCount(PieceStockType type) => type switch
    {
        PieceStockType.Road => Roads,
        PieceStockType.Boat => Boats,
        PieceStockType.Nha => Nhas,
        PieceStockType.Dinh => Dinhs,
        PieceStockType.XuongNghe => XuongNghes,
        PieceStockType.Dike => Dikes,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };
}

public sealed record CostTable(
    IReadOnlyDictionary<ResourceType, int> Road,
    IReadOnlyDictionary<ResourceType, int> Boat,
    IReadOnlyDictionary<ResourceType, int> BoatWithBenThuyen,
    IReadOnlyDictionary<ResourceType, int> Nha,
    IReadOnlyDictionary<ResourceType, int> Dinh,
    IReadOnlyDictionary<ResourceType, int> XuongNghe,
    IReadOnlyDictionary<ResourceType, int> XuongNgheThoCa,
    IReadOnlyDictionary<ResourceType, int> Dike,
    IReadOnlyDictionary<ResourceType, int> HuongUoc);

public sealed record GameConfig(
    string ConfigName,
    string ConfigVersion,
    int VictoryPointsToWin,
    int MinPlayers,
    int MaxPlayers,
    int HoiLangCountPerGame,
    int ChoPhienIntervalRounds,
    int ChoPhienMarketTradesPerPlayer,
    int ChoPhienMarketRatio,
    int ChoPhienFreeTradeSeconds,
    int DefaultMarketRatio,
    int ReducedMarketRatio,
    int GoodsBuildValue,
    int GoodsMarketValue,
    int GoodsPerVictoryPoint,
    int MaxGoodsVictoryPoints,
    int DefaultHandDiscardLimit,
    int KhoThocHandDiscardLimit,
    int MissedTurnsToAbandon,
    int MinLongestChainForHoiLang,
    int MinTuanPhuForHoiLang,
    int MinRiverEdges,
    int MaxRiverEdges,
    TimerConfig Timers,
    IReadOnlyDictionary<TileType, int> TileCounts,
    IReadOnlyList<int> NumberTokens,
    IReadOnlyDictionary<ResourceType, int> BankRawSupply,
    IReadOnlyDictionary<GoodsType, int> BankGoodsSupply,
    IReadOnlyDictionary<HuongUocType, int> HuongUocDeckCounts,
    PlayerStockConfig PlayerStock,
    CostTable Costs,
    IReadOnlyDictionary<int, int> DiceProbabilities)
{
    public static GameConfig CreateDefault() => new(
        ConfigName: "default-rules",
        ConfigVersion: "1.0.0",
        VictoryPointsToWin: 10,
        MinPlayers: 3,
        MaxPlayers: 4,
        HoiLangCountPerGame: 2,
        ChoPhienIntervalRounds: 4,
        ChoPhienMarketTradesPerPlayer: 2,
        ChoPhienMarketRatio: 2,
        ChoPhienFreeTradeSeconds: 120,
        DefaultMarketRatio: 4,
        ReducedMarketRatio: 3,
        GoodsBuildValue: 2,
        GoodsMarketValue: 3,
        GoodsPerVictoryPoint: 3,
        MaxGoodsVictoryPoints: 2,
        DefaultHandDiscardLimit: 7,
        KhoThocHandDiscardLimit: 9,
        MissedTurnsToAbandon: 3,
        MinLongestChainForHoiLang: 5,
        MinTuanPhuForHoiLang: 3,
        MinRiverEdges: 8,
        MaxRiverEdges: 12,
        Timers: new TimerConfig(TradeSeconds: 60, BuildSeconds: 90, DiscardSeconds: 30),
        TileCounts: new Dictionary<TileType, int>
        {
            [TileType.DongLua] = 4,
            [TileType.RungTre] = 4,
            [TileType.LoGom] = 3,
            [TileType.VuonDau] = 3,
            [TileType.BenCa] = 4,
            [TileType.DongHoang] = 1
        },
        NumberTokens: [2, 3, 3, 4, 4, 5, 5, 6, 6, 8, 8, 9, 9, 10, 10, 11, 11, 12],
        BankRawSupply: new Dictionary<ResourceType, int>
        {
            [ResourceType.Lua] = 19,
            [ResourceType.Tre] = 19,
            [ResourceType.Gom] = 19,
            [ResourceType.To] = 19,
            [ResourceType.Ca] = 19
        },
        BankGoodsSupply: new Dictionary<GoodsType, int>
        {
            [GoodsType.LuaSilk] = 12,
            [GoodsType.GomMen] = 12,
            [GoodsType.Mam] = 12
        },
        HuongUocDeckCounts: new Dictionary<HuongUocType, int>
        {
            [HuongUocType.TuanPhu] = 6,
            [HuongUocType.GiupNhau] = 3,
            [HuongUocType.DongKhoi] = 3,
            [HuongUocType.KhuyenHoc] = 2,
            [HuongUocType.MoDuong] = 2,
            [HuongUocType.DapDeKhan] = 2,
            [HuongUocType.ThuMua] = 2,
            [HuongUocType.MuaVang] = 2,
            [HuongUocType.BiaTienSi] = 1,
            [HuongUocType.VanChi] = 1,
            [HuongUocType.MieuTho] = 1
        },
        PlayerStock: new PlayerStockConfig(Roads: 15, Boats: 6, Nhas: 5, Dinhs: 4, XuongNghes: 3, Dikes: 3),
        Costs: new CostTable(
            Road: new Dictionary<ResourceType, int> { [ResourceType.Tre] = 1, [ResourceType.Lua] = 1 },
            Boat: new Dictionary<ResourceType, int> { [ResourceType.Tre] = 1, [ResourceType.To] = 1 },
            BoatWithBenThuyen: new Dictionary<ResourceType, int> { [ResourceType.Tre] = 1 },
            Nha: new Dictionary<ResourceType, int>
            {
                [ResourceType.Tre] = 1,
                [ResourceType.Lua] = 1,
                [ResourceType.Ca] = 1,
                [ResourceType.Gom] = 1
            },
            Dinh: new Dictionary<ResourceType, int> { [ResourceType.Lua] = 2, [ResourceType.Gom] = 3 },
            XuongNghe: new Dictionary<ResourceType, int>
            {
                [ResourceType.Tre] = 1,
                [ResourceType.To] = 1,
                [ResourceType.Gom] = 1
            },
            XuongNgheThoCa: new Dictionary<ResourceType, int> { [ResourceType.Tre] = 1, [ResourceType.To] = 1 },
            Dike: new Dictionary<ResourceType, int> { [ResourceType.Tre] = 1, [ResourceType.Lua] = 1 },
            HuongUoc: new Dictionary<ResourceType, int>
            {
                [ResourceType.Lua] = 1,
                [ResourceType.Ca] = 1,
                [ResourceType.To] = 1
            }),
        DiceProbabilities: new Dictionary<int, int>
        {
            [2] = 1,
            [3] = 2,
            [4] = 3,
            [5] = 4,
            [6] = 5,
            [8] = 5,
            [9] = 4,
            [10] = 3,
            [11] = 2,
            [12] = 1
        });

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ConfigName) || string.IsNullOrWhiteSpace(ConfigVersion))
            throw new ConfigInvalidException("ConfigName and ConfigVersion are required.");
        if (VictoryPointsToWin < 4 || VictoryPointsToWin > 30)
            throw new ConfigInvalidException($"VictoryPointsToWin out of range: {VictoryPointsToWin}.");
        if (MinPlayers < 2 || MaxPlayers > 4 || MinPlayers > MaxPlayers)
            throw new ConfigInvalidException($"Invalid player bounds: {MinPlayers}..{MaxPlayers}.");
        if (HoiLangCountPerGame < 0 || HoiLangCountPerGame > 10)
            throw new ConfigInvalidException($"Invalid HoiLangCountPerGame: {HoiLangCountPerGame}.");
        if (ChoPhienIntervalRounds < 1)
            throw new ConfigInvalidException($"ChoPhienIntervalRounds must be >= 1.");
        if (ChoPhienMarketTradesPerPlayer <= 0)
            throw new ConfigInvalidException($"ChoPhienMarketTradesPerPlayer must be positive (found {ChoPhienMarketTradesPerPlayer}).");
        if (ChoPhienFreeTradeSeconds <= 0)
            throw new ConfigInvalidException($"ChoPhienFreeTradeSeconds must be positive (found {ChoPhienFreeTradeSeconds}).");
        if (DefaultMarketRatio < 2 || ReducedMarketRatio < 2 || ChoPhienMarketRatio < 1)
            throw new ConfigInvalidException("Market ratios must be valid positive integers.");
        if (GoodsBuildValue <= 0 || GoodsMarketValue <= 0 || GoodsPerVictoryPoint <= 0)
            throw new ConfigInvalidException("GoodsBuildValue, GoodsMarketValue, and GoodsPerVictoryPoint must be positive.");
        if (MaxGoodsVictoryPoints < 0)
            throw new ConfigInvalidException($"MaxGoodsVictoryPoints cannot be negative (found {MaxGoodsVictoryPoints}).");
        if (DefaultHandDiscardLimit < 1 || KhoThocHandDiscardLimit < DefaultHandDiscardLimit)
            throw new ConfigInvalidException("Hand discard limits are invalid.");
        if (MissedTurnsToAbandon <= 0)
            throw new ConfigInvalidException($"MissedTurnsToAbandon must be positive (found {MissedTurnsToAbandon}).");
        if (MinLongestChainForHoiLang <= 0 || MinTuanPhuForHoiLang <= 0)
            throw new ConfigInvalidException("HoiLang minimum thresholds must be positive.");
        if (MinRiverEdges < 4 || MaxRiverEdges < MinRiverEdges)
            throw new ConfigInvalidException($"Invalid river edge bounds: {MinRiverEdges}..{MaxRiverEdges}.");
        if (Timers is null || Timers.TradeSeconds <= 0 || Timers.BuildSeconds <= 0 || Timers.DiscardSeconds <= 0)
            throw new ConfigInvalidException("Timer durations must be positive.");
        if (TileCounts is null || TileCounts.Values.Sum() != 19)
            throw new ConfigInvalidException($"TileCounts must total 19 hexes (found {TileCounts?.Values.Sum() ?? 0}).");
        if (TileCounts.GetValueOrDefault(TileType.DongHoang) != 1)
            throw new ConfigInvalidException("Exactly 1 DongHoang tile is required.");
        if (NumberTokens is null || NumberTokens.Count != 18 || NumberTokens.Contains(7))
            throw new ConfigInvalidException("NumberTokens must contain 18 tokens and exclude 7.");
        if (BankRawSupply is null ||
            Enum.GetValues<ResourceType>().Any(r => !BankRawSupply.TryGetValue(r, out int v) || v <= 0))
            throw new ConfigInvalidException("BankRawSupply must define positive supply for all 5 ResourceType entries.");
        if (BankGoodsSupply is null ||
            Enum.GetValues<GoodsType>().Any(g => !BankGoodsSupply.TryGetValue(g, out int v) || v <= 0))
            throw new ConfigInvalidException("BankGoodsSupply must define positive supply for all 3 GoodsType entries.");
        if (HuongUocDeckCounts is null || HuongUocDeckCounts.Values.Sum() <= 0 || HuongUocDeckCounts.Values.Any(v => v < 0))
            throw new ConfigInvalidException("HuongUocDeckCounts must be non-negative and non-empty.");
        if (PlayerStock is null || PlayerStock.Roads <= 0 || PlayerStock.Boats <= 0 || PlayerStock.Nhas <= 0 ||
            PlayerStock.Dinhs <= 0 || PlayerStock.XuongNghes <= 0 || PlayerStock.Dikes <= 0)
            throw new ConfigInvalidException("PlayerStock limits must all be positive.");
        if (Costs is null)
            throw new ConfigInvalidException("Costs table is required.");
    }

    public int GetDicePips(int token) => DiceProbabilities.GetValueOrDefault(token, 0);
}
