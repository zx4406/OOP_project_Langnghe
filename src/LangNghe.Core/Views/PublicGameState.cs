using LangNghe.Core.Common;
using LangNghe.Core.Engine;

namespace LangNghe.Core.Views;

public sealed record PublicTileView(
    string TileId,
    int Q,
    int R,
    TileType TileType,
    int? NumberToken,
    bool HasNuocLon,
    bool HasDike,
    string? DikeOwnerId);

public sealed record PublicBuildingView(
    string VertexId,
    string OwnerId,
    string BuildingKind,
    DinhBenefit? Benefit,
    bool HasXuongNghe,
    bool XuongNgheUsedThisTurn);

public sealed record PublicPathPieceView(
    string EdgeId,
    string OwnerId,
    string PieceKind);

public sealed record PublicBankView(
    IReadOnlyDictionary<ResourceType, int> RawSupply,
    IReadOnlyDictionary<GoodsType, int> GoodsSupply,
    int HuongUocRemaining);

public sealed record PublicPlayerView(
    string Id,
    string Name,
    string Color,
    ClanId ClanId,
    bool IsBot,
    PlayerPresence Presence,
    int MissedTurns,
    int PublicVp,
    int TotalRawCards,
    int TotalGoodsCards,
    int TotalHuongUocCards,
    int TuanPhuPlayed,
    int TotalMamCrafted,
    int TotalDikesBuilt,
    int MaxSingleRollProduction,
    int LongestChain,
    IReadOnlyList<DinhBenefit> DinhBenefits,
    IReadOnlyDictionary<PieceStockType, int> Stock,
    int ChoPhienMarketTradesUsed,
    VpBreakdown? RevealedVpBreakdown);

public sealed record PublicHoiLangView(
    HoiLangType Type,
    bool StealAllowed,
    string? HolderPlayerId,
    int HolderMetric,
    IReadOnlyDictionary<string, string> ProgressByPlayer);

public sealed record PublicTradeOfferView(
    string Id,
    string FromPlayerId,
    string? ToPlayerId,
    IReadOnlyDictionary<ResourceType, int> GiveRaw,
    IReadOnlyDictionary<GoodsType, int> GiveGoods,
    IReadOnlyDictionary<ResourceType, int> WantRaw,
    IReadOnlyDictionary<GoodsType, int> WantGoods,
    TradeOfferStatus Status,
    IReadOnlyList<string>? DeclinedByPlayerIds = null);

public sealed record PublicGameState(
    string GameId,
    GameConfig Config,
    int Round,
    int TurnNumber,
    TurnPhase Phase,
    string CurrentPlayerId,
    IReadOnlyList<string> PendingPlayers,
    int SetupStepIndex,
    bool ExpectingSetupRoad,
    string? PendingSetupAnchorVertexId,
    (int Die1, int Die2)? LastDice,
    string? WinnerId,
    int RoundsCompletedSinceChoPhien,
    int TurnsCompletedInCurrentRound,
    IReadOnlyList<PublicTileView> Tiles,
    IReadOnlyList<string> RiverEdgeIds,
    IReadOnlyList<PublicBuildingView> Buildings,
    IReadOnlyList<PublicPathPieceView> PathPieces,
    PublicBankView Bank,
    IReadOnlyList<PublicPlayerView> Players,
    IReadOnlyList<PublicHoiLangView> ActiveHoiLangs,
    IReadOnlyList<PublicTradeOfferView> TradeOffers);
