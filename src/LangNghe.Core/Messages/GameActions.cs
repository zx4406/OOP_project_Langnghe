using LangNghe.Core.Common;

namespace LangNghe.Core.Messages;

public abstract record GameAction(string PlayerId);

public sealed record RollFirstPlayerAction(string PlayerId) : GameAction(PlayerId);

public sealed record SetupPlaceNhaAction(string PlayerId, string VertexId) : GameAction(PlayerId);

public sealed record SetupPlaceRoadAction(string PlayerId, string EdgeId) : GameAction(PlayerId);

public sealed record RollDiceAction(string PlayerId) : GameAction(PlayerId);

public sealed record DiscardCardsAction(
    string PlayerId,
    IReadOnlyDictionary<ResourceType, int> RawCards,
    IReadOnlyDictionary<GoodsType, int>? GoodsCards = null) : GameAction(PlayerId);

public sealed record MoveNuocLonAction(string PlayerId, string TargetTileId) : GameAction(PlayerId);

public sealed record ProposeTradeAction(
    string PlayerId,
    string? TargetPlayerId,
    IReadOnlyDictionary<ResourceType, int> GiveRaw,
    IReadOnlyDictionary<GoodsType, int> GiveGoods,
    IReadOnlyDictionary<ResourceType, int> WantRaw,
    IReadOnlyDictionary<GoodsType, int> WantGoods) : GameAction(PlayerId);

public sealed record RespondTradeAction(
    string PlayerId,
    string OfferId,
    bool Accept) : GameAction(PlayerId);

public sealed record BankTradeAction(
    string PlayerId,
    ResourceType GiveResource,
    ResourceType ReceiveResource) : GameAction(PlayerId);

public sealed record LuxuryTradeAction(
    string PlayerId,
    GoodsType GiveGoods,
    IReadOnlyDictionary<ResourceType, int> ReceiveResources) : GameAction(PlayerId);

public sealed record ChoPhienMarketTradeAction(
    string PlayerId,
    ResourceType GiveResource,
    ResourceType ReceiveResource) : GameAction(PlayerId);

public sealed record EndChoPhienFreeTradeAction(string PlayerId) : GameAction(PlayerId);

public sealed record BuildRoadAction(
    string PlayerId,
    string EdgeId,
    IReadOnlyDictionary<GoodsType, int>? LuxuryPayment = null) : GameAction(PlayerId);

public sealed record BuildBoatAction(
    string PlayerId,
    string EdgeId,
    IReadOnlyDictionary<GoodsType, int>? LuxuryPayment = null) : GameAction(PlayerId);

public sealed record BuildNhaAction(
    string PlayerId,
    string VertexId,
    IReadOnlyDictionary<GoodsType, int>? LuxuryPayment = null) : GameAction(PlayerId);

public sealed record UpgradeDinhAction(
    string PlayerId,
    string VertexId,
    DinhBenefit Benefit,
    IReadOnlyDictionary<GoodsType, int>? LuxuryPayment = null) : GameAction(PlayerId);

public sealed record AttachXuongNgheAction(
    string PlayerId,
    string VertexId,
    IReadOnlyDictionary<GoodsType, int>? LuxuryPayment = null) : GameAction(PlayerId);

public sealed record CraftGoodsAction(
    string PlayerId,
    string BuildingVertexId,
    GoodsType GoodsType) : GameAction(PlayerId);

public sealed record BuildDikeAction(
    string PlayerId,
    string TileId,
    IReadOnlyDictionary<GoodsType, int>? LuxuryPayment = null) : GameAction(PlayerId);

public sealed record BuyHuongUocAction(
    string PlayerId,
    IReadOnlyDictionary<GoodsType, int>? LuxuryPayment = null) : GameAction(PlayerId);

public sealed record PlayHuongUocAction(
    string PlayerId,
    string CardInstanceId,
    string? TargetTileId = null,
    IReadOnlyList<ResourceType>? ChosenResources = null,
    IReadOnlyDictionary<string, ResourceType>? OtherPlayerResources = null,
    IReadOnlyList<string>? TargetEdgeIds = null,
    IReadOnlyList<string>? TargetTileIds = null,
    int? ChosenNumber = null) : GameAction(PlayerId);

public sealed record EndPhaseAction(string PlayerId) : GameAction(PlayerId);

public sealed record SetAwayAction(
    string PlayerId,
    bool IsAway,
    bool EnableBotTakeover = false) : GameAction(PlayerId);

public sealed record AbandonAction(string PlayerId) : GameAction(PlayerId);

/// <summary>
/// Server-only timeout command dispatched by TurnTimerService.
/// Never exposed via ClientGameActionDto (GDD Section 16.3).
/// </summary>
public sealed record TimeoutAction(string PlayerId, TurnPhase ExpectedPhase) : GameAction(PlayerId);
