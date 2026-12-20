namespace LangNghe.Core.Common;

public enum ResourceType
{
    Lua,
    Tre,
    Gom,
    To,
    Ca
}

public enum GoodsType
{
    LuaSilk,
    GomMen,
    Mam
}

public enum TileType
{
    DongLua,
    RungTre,
    LoGom,
    VuonDau,
    BenCa,
    DongHoang
}

public enum DinhBenefit
{
    ChoLang,
    KhoThoc,
    BenThuyen
}

public enum ClanId
{
    LyTruong,
    ThuongLai,
    ThoCa,
    ChaiLuoi,
    TamTang
}

public enum HuongUocType
{
    TuanPhu,
    GiupNhau,
    DongKhoi,
    KhuyenHoc,
    MoDuong,
    DapDeKhan,
    ThuMua,
    MuaVang,
    BiaTienSi,
    VanChi,
    MieuTho
}

public enum HoiLangType
{
    BachNghe,
    DuongLangDaiNhat,
    LangVenSong,
    DaiPhu,
    GiuDe,
    DinhBaGian,
    XuongLang,
    LangMam,
    MuaBoiThu,
    DoiTuanPhu
}

public enum TurnPhase
{
    RollFirstPlayer,
    Setup,
    RollDice,
    NuocLonDiscard,
    NuocLonMove,
    Trade,
    BuildAndAction,
    ChoPhienMarket,
    ChoPhienFreeTrade,
    Finished
}

public enum PlayerPresence
{
    Active,
    TemporarilyAway,
    BotTakeover,
    Abandoned
}

public enum PieceStockType
{
    Road,
    Boat,
    Nha,
    Dinh,
    XuongNghe,
    Dike
}

public enum TradeOfferStatus
{
    Pending,
    Accepted,
    Declined,
    Cancelled
}

public enum EventVisibility
{
    Public,
    PrivateToPlayer,
    PublicWithPrivateDetail
}

public enum EventCode
{
    GameStarted,
    FirstPlayerRolled,
    FirstPlayerSelected,
    SetupNhaPlaced,
    SetupRoadPlaced,
    SetupResourcesGranted,
    DiceRolled,
    ResourcesProduced,
    BankShortage,
    NuocLonTriggered,
    CardsDiscarded,
    NuocLonMoved,
    AlluvialBonusGranted,
    TradeProposed,
    TradeAccepted,
    TradeDeclined,
    TradeCancelled,
    BankTraded,
    LuxuryTraded,
    ChoPhienStarted,
    ChoPhienMarketTraded,
    ChoPhienFreeTradeStarted,
    ChoPhienEnded,
    RoadBuilt,
    BoatBuilt,
    NhaBuilt,
    DinhUpgraded,
    XuongNgheAttached,
    GoodsCrafted,
    DikeBuilt,
    HuongUocBought,
    HuongUocPlayed,
    FishSpoiled,
    HoiLangAwarded,
    HoiLangStolen,
    HoiLangReturned,
    PhaseChanged,
    TurnEnded,
    PlayerAway,
    PlayerReturned,
    PlayerAbandoned,
    PhaseTimedOut,
    GameWon
}

public enum ErrorCode
{
    InvalidAction,
    NotYourTurn,
    InvalidPhase,
    InvalidPhaseTransition,
    InsufficientResources,
    InsufficientStock,
    InsufficientBankSupply,
    InvalidVertex,
    VertexOccupied,
    DistanceRuleViolated,
    NotConnected,
    InvalidEdge,
    EdgeOccupied,
    RoadOnRiverForbidden,
    BoatOnRegularEdgeForbidden,
    BoatForbiddenInSetup,
    InvalidTile,
    NuocLonSameTile,
    TileProtectedByDike,
    DikeAlreadyExists,
    DikeNotAdjacentToBuilding,
    BuildingNotOwned,
    BuildingAlreadyDinh,
    XuongNgheAlreadyAttached,
    NoXuongNghe,
    XuongNgheAlreadyUsed,
    InvalidDiscardCount,
    ChaiLuoiCannotDiscardCa,
    CardNotFound,
    CardDrawnThisTurn,
    HuongUocAlreadyPlayedThisTurn,
    HuongUocDeckEmpty,
    InvalidTrade,
    TradeGiftForbidden,
    TradeNotPending,
    ChoPhienLimitReached,
    GameAlreadyFinished,
    PlayerAbandoned,
    InvalidConfig,
    SaveCorrupted
}

public static class DomainEnumExtensions
{
    public static ResourceType? ToResourceType(this TileType tileType) => tileType switch
    {
        TileType.DongLua => ResourceType.Lua,
        TileType.RungTre => ResourceType.Tre,
        TileType.LoGom => ResourceType.Gom,
        TileType.VuonDau => ResourceType.To,
        TileType.BenCa => ResourceType.Ca,
        TileType.DongHoang => null,
        _ => null
    };

    public static ResourceType GetCraftInputResource(this GoodsType goodsType) => goodsType switch
    {
        GoodsType.LuaSilk => ResourceType.To,
        GoodsType.GomMen => ResourceType.Gom,
        GoodsType.Mam => ResourceType.Ca,
        _ => throw new ArgumentOutOfRangeException(nameof(goodsType), goodsType, null)
    };

    public static bool IsHiddenVpCard(this HuongUocType cardType) => cardType is
        HuongUocType.BiaTienSi or HuongUocType.VanChi or HuongUocType.MieuTho;
}
