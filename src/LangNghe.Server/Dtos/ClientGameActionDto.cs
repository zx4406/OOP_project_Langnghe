using System.Text.Json.Serialization;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Messages;

namespace LangNghe.Server.Dtos;

/// <summary>
/// Polymorphic client-initiated action DTO (GDD Section 16.3).
/// SECURITY INVARIANT: Intentionally EXCLUDES TimeoutAction — only the server's TurnTimerService
/// may synthesize and dispatch TimeoutAction.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RollFirstPlayerActionDto), "RollFirstPlayer")]
[JsonDerivedType(typeof(SetupPlaceNhaActionDto), "SetupPlaceNha")]
[JsonDerivedType(typeof(SetupPlaceRoadActionDto), "SetupPlaceRoad")]
[JsonDerivedType(typeof(RollDiceActionDto), "RollDice")]
[JsonDerivedType(typeof(BuildRoadActionDto), "BuildRoad")]
[JsonDerivedType(typeof(BuildBoatActionDto), "BuildBoat")]
[JsonDerivedType(typeof(BuildNhaActionDto), "BuildNha")]
[JsonDerivedType(typeof(UpgradeToDinhActionDto), "UpgradeToDinh")]
[JsonDerivedType(typeof(AttachXuongNgheActionDto), "AttachXuongNghe")]
[JsonDerivedType(typeof(BuildDikeActionDto), "BuildDike")]
[JsonDerivedType(typeof(BuyHuongUocActionDto), "BuyHuongUoc")]
[JsonDerivedType(typeof(CraftGoodsActionDto), "CraftGoods")]
[JsonDerivedType(typeof(PlayHuongUocActionDto), "PlayHuongUoc")]
[JsonDerivedType(typeof(DiscardCardsActionDto), "DiscardCards")]
[JsonDerivedType(typeof(MoveNuocLonActionDto), "MoveNuocLon")]
[JsonDerivedType(typeof(ProposeTradeActionDto), "ProposeTrade")]
[JsonDerivedType(typeof(AcceptTradeActionDto), "AcceptTrade")]
[JsonDerivedType(typeof(DeclineTradeActionDto), "DeclineTrade")]
[JsonDerivedType(typeof(BankTradeActionDto), "BankTrade")]
[JsonDerivedType(typeof(ConvertLuxuryActionDto), "ConvertLuxury")]
[JsonDerivedType(typeof(ChoPhienTradeActionDto), "ChoPhienTrade")]
[JsonDerivedType(typeof(EndPhaseActionDto), "EndPhase")]
[JsonDerivedType(typeof(SetAwayActionDto), "SetAway")]
[JsonDerivedType(typeof(AbandonActionDto), "Abandon")]
[JsonDerivedType(typeof(SendChatActionDto), "SendChat")]
public abstract record ClientGameActionDto
{
    public virtual bool IsChatAction => false;

    public virtual string? ExtractChatMessage() => null;

    public abstract GameAction ToDomainAction(string playerId, GameState state);

    protected static IReadOnlyDictionary<GoodsType, int>? ParseLuxuryPayment(
        IReadOnlyDictionary<string, int>? rawMap,
        GameState state,
        Player player,
        IReadOnlyDictionary<ResourceType, int> requiredCost)
    {
        if (rawMap is { Count: > 0 })
        {
            var parsed = new Dictionary<GoodsType, int>();
            foreach ((string key, int qty) in rawMap)
            {
                if (qty > 0 && Enum.TryParse<GoodsType>(key, ignoreCase: true, out GoodsType g))
                {
                    parsed[g] = parsed.GetValueOrDefault(g) + qty;
                }
            }

            return parsed.Count > 0 ? parsed : null;
        }

        // Auto-select minimal luxury payment if raw resources alone fall short (GDD Section 4: 1 luxury = 2 raw)
        int missing = 0;
        foreach ((ResourceType res, int need) in requiredCost)
        {
            int have = player.Hand.GetRaw(res);
            if (have < need)
            {
                missing += need - have;
            }
        }

        if (missing <= 0)
        {
            return null;
        }

        int neededLuxury = (missing + state.Config.GoodsBuildValue - 1) / state.Config.GoodsBuildValue;
        var autoLux = new Dictionary<GoodsType, int>();
        int remaining = neededLuxury;
        foreach (GoodsType g in Enum.GetValues<GoodsType>())
        {
            if (remaining <= 0) break;
            int available = player.Hand.GetGoods(g);
            if (available <= 0) continue;
            int take = Math.Min(available, remaining);
            autoLux[g] = take;
            remaining -= take;
        }

        return remaining == 0 ? autoLux : null;
    }

    protected static (Dictionary<ResourceType, int> Raw, Dictionary<GoodsType, int> Goods) SplitCardMap(
        IReadOnlyDictionary<string, int>? combined)
    {
        var raw = new Dictionary<ResourceType, int>();
        var goods = new Dictionary<GoodsType, int>();
        if (combined is null)
        {
            return (raw, goods);
        }

        foreach ((string key, int qty) in combined)
        {
            if (qty <= 0) continue;
            if (Enum.TryParse<ResourceType>(key, ignoreCase: true, out ResourceType r))
            {
                raw[r] = raw.GetValueOrDefault(r) + qty;
            }
            else if (Enum.TryParse<GoodsType>(key, ignoreCase: true, out GoodsType g))
            {
                goods[g] = goods.GetValueOrDefault(g) + qty;
            }
        }

        return (raw, goods);
    }
}

public sealed record RollFirstPlayerActionDto : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new RollFirstPlayerAction(playerId);
}

public sealed record SetupPlaceNhaActionDto(string VertexId) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new SetupPlaceNhaAction(playerId, VertexId);
}

public sealed record SetupPlaceRoadActionDto(string EdgeId) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new SetupPlaceRoadAction(playerId, EdgeId);
}

public sealed record RollDiceActionDto : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new RollDiceAction(playerId);
}

public sealed record BuildRoadActionDto(
    string EdgeId,
    IReadOnlyDictionary<string, int>? LuxuryPayment = null) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        Player player = state.GetPlayer(playerId);
        return new BuildRoadAction(playerId, EdgeId, ParseLuxuryPayment(LuxuryPayment, state, player, state.Config.Costs.Road));
    }
}

public sealed record BuildBoatActionDto(
    string EdgeId,
    IReadOnlyDictionary<string, int>? LuxuryPayment = null) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        Player player = state.GetPlayer(playerId);
        IReadOnlyDictionary<ResourceType, int> cost = state.Board.PlayerHasDinhBenefit(playerId, DinhBenefit.BenThuyen)
            ? state.Config.Costs.BoatWithBenThuyen
            : state.Config.Costs.Boat;
        return new BuildBoatAction(playerId, EdgeId, ParseLuxuryPayment(LuxuryPayment, state, player, cost));
    }
}

public sealed record BuildNhaActionDto(
    string VertexId,
    IReadOnlyDictionary<string, int>? LuxuryPayment = null) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        Player player = state.GetPlayer(playerId);
        return new BuildNhaAction(playerId, VertexId, ParseLuxuryPayment(LuxuryPayment, state, player, state.Config.Costs.Nha));
    }
}

public sealed record UpgradeToDinhActionDto(
    string VertexId,
    DinhBenefit Benefit,
    IReadOnlyDictionary<string, int>? LuxuryPayment = null) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        Player player = state.GetPlayer(playerId);
        return new UpgradeDinhAction(playerId, VertexId, Benefit, ParseLuxuryPayment(LuxuryPayment, state, player, state.Config.Costs.Dinh));
    }
}

public sealed record AttachXuongNgheActionDto(
    string VertexId,
    IReadOnlyDictionary<string, int>? LuxuryPayment = null) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        Player player = state.GetPlayer(playerId);
        IReadOnlyDictionary<ResourceType, int> cost = player.Clan.GetXuongNgheCost(state.Config);
        return new AttachXuongNgheAction(playerId, VertexId, ParseLuxuryPayment(LuxuryPayment, state, player, cost));
    }
}

public sealed record BuildDikeActionDto(
    string HexId,
    IReadOnlyDictionary<string, int>? LuxuryPayment = null) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        Player player = state.GetPlayer(playerId);
        return new BuildDikeAction(playerId, HexId, ParseLuxuryPayment(LuxuryPayment, state, player, state.Config.Costs.Dike));
    }
}

public sealed record BuyHuongUocActionDto(
    IReadOnlyDictionary<string, int>? LuxuryPayment = null) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        Player player = state.GetPlayer(playerId);
        return new BuyHuongUocAction(playerId, ParseLuxuryPayment(LuxuryPayment, state, player, state.Config.Costs.HuongUoc));
    }
}

public sealed record CraftGoodsActionDto(
    GoodsType Goods,
    string? BuildingVertexId = null) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        string? vertexId = BuildingVertexId;
        if (string.IsNullOrWhiteSpace(vertexId))
        {
            vertexId = state.Board.GetBuildingsOwnedBy(playerId)
                .FirstOrDefault(b => b.HasXuongNghe && !b.XuongNgheUsedThisTurn)
                ?.VertexId;
        }

        if (string.IsNullOrWhiteSpace(vertexId))
        {
            throw new InvalidMoveException(ErrorCode.NoXuongNghe,
                "No available unused XuongNghe found for crafting.");
        }

        return new CraftGoodsAction(playerId, vertexId, Goods);
    }
}

public sealed record PlayHuongUocActionDto(
    HuongUocType CardType,
    string? InstanceId = null,
    string? TargetHexId = null,
    IReadOnlyList<string>? TargetHexIds = null,
    IReadOnlyList<string>? TargetEdgeIds = null,
    IReadOnlyList<ResourceType>? ChosenResources = null,
    ResourceType? MonopolyResource = null,
    int? ChosenNumber = null) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        Player player = state.GetPlayer(playerId);

        string? resolvedInstanceId = InstanceId;
        if (string.IsNullOrWhiteSpace(resolvedInstanceId))
        {
            HuongUocHandEntry? entry = player.Hand.HuongUocCards
                .FirstOrDefault(c => c.Card.Type == CardType &&
                                     (c.Card.IsHiddenVpCard || c.DrawnOnTurnNumber < state.TurnState.TurnNumber))
                ?? player.Hand.HuongUocCards.FirstOrDefault(c => c.Card.Type == CardType);

            if (entry is null)
            {
                throw new InvalidMoveException(ErrorCode.CardNotFound,
                    $"No HuongUoc card of type {CardType} found in hand.");
            }

            resolvedInstanceId = entry.InstanceId;
        }

        string? targetTileId = TargetHexId;
        if (CardType == HuongUocType.TuanPhu && string.IsNullOrWhiteSpace(targetTileId))
        {
            targetTileId = state.Board.Tiles.Keys
                .OrderBy(k => k, StringComparer.Ordinal)
                .FirstOrDefault(tid => state.Board.CanMoveNuocLon(tid));
        }

        IReadOnlyList<ResourceType>? chosenResources = ChosenResources;
        if (CardType == HuongUocType.ThuMua && MonopolyResource.HasValue)
        {
            chosenResources = [MonopolyResource.Value];
        }
        else if (CardType is HuongUocType.DongKhoi or HuongUocType.GiupNhau && (chosenResources is null || chosenResources.Count == 0))
        {
            chosenResources = PickAvailableBankResources(state, count: 2);
        }

        IReadOnlyList<string>? targetTileIds = TargetHexIds;
        if (CardType == HuongUocType.DapDeKhan && (targetTileIds is null || targetTileIds.Count == 0))
        {
            if (!string.IsNullOrWhiteSpace(TargetHexId))
            {
                targetTileIds = [TargetHexId];
            }
            else
            {
                int limit = Math.Min(2, player.GetStock(PieceStockType.Dike));
                targetTileIds = state.Board.Tiles.Keys
                    .OrderBy(k => k, StringComparer.Ordinal)
                    .Where(tid => state.Board.CanPlaceDike(tid, playerId))
                    .Take(limit)
                    .ToArray();
            }
        }

        IReadOnlyList<string>? targetEdgeIds = TargetEdgeIds;
        if (CardType == HuongUocType.MoDuong && (targetEdgeIds is null || targetEdgeIds.Count == 0))
        {
            targetEdgeIds = PickSequentialMoDuongEdges(state, player);
        }

        int? chosenNumber = ChosenNumber;
        if (CardType == HuongUocType.MuaVang && !chosenNumber.HasValue)
        {
            chosenNumber = PickBestProductionNumber(state, playerId);
        }

        return new PlayHuongUocAction(
            PlayerId: playerId,
            CardInstanceId: resolvedInstanceId,
            TargetTileId: targetTileId,
            ChosenResources: chosenResources,
            OtherPlayerResources: null,
            TargetEdgeIds: targetEdgeIds,
            TargetTileIds: targetTileIds,
            ChosenNumber: chosenNumber);
    }

    private static IReadOnlyList<ResourceType> PickAvailableBankResources(GameState state, int count)
    {
        var picked = new List<ResourceType>(count);
        var remainingByType = Enum.GetValues<ResourceType>()
            .ToDictionary(r => r, r => state.Bank.GetRawCount(r));

        while (picked.Count < count)
        {
            bool addedAny = false;
            foreach (ResourceType res in Enum.GetValues<ResourceType>())
            {
                if (picked.Count >= count) break;
                if (remainingByType[res] > 0)
                {
                    picked.Add(res);
                    remainingByType[res]--;
                    addedAny = true;
                }
            }

            if (!addedAny)
            {
                break;
            }
        }

        return picked;
    }

    private static IReadOnlyList<string> PickSequentialMoDuongEdges(GameState state, Player player)
    {
        var chosen = new List<string>(2);
        Board simBoard = state.Board.Clone();
        int roadsLeft = player.GetStock(PieceStockType.Road);
        int boatsLeft = player.GetStock(PieceStockType.Boat);

        for (int step = 0; step < 2; step++)
        {
            string? nextRoad = roadsLeft > 0
                ? simBoard.Topology.Edges.Keys
                    .OrderBy(k => k, StringComparer.Ordinal)
                    .FirstOrDefault(eid => simBoard.CanPlacePathPiece(new Road(eid, player.Id), isSetup: false))
                : null;

            if (nextRoad is not null)
            {
                simBoard.PlacePathPiece(new Road(nextRoad, player.Id), isSetup: false);
                chosen.Add(nextRoad);
                roadsLeft--;
                continue;
            }

            string? nextBoat = boatsLeft > 0
                ? simBoard.RiverEdgeIds
                    .OrderBy(k => k, StringComparer.Ordinal)
                    .FirstOrDefault(eid => simBoard.CanPlacePathPiece(new Boat(eid, player.Id), isSetup: false))
                : null;

            if (nextBoat is not null)
            {
                simBoard.PlacePathPiece(new Boat(nextBoat, player.Id), isSetup: false);
                chosen.Add(nextBoat);
                boatsLeft--;
                continue;
            }

            break;
        }

        return chosen;
    }

    private static int PickBestProductionNumber(GameState state, string playerId)
    {
        var scores = new Dictionary<int, int>();
        foreach (Tile tile in state.Board.Tiles.Values)
        {
            if (!tile.NumberToken.HasValue || tile.NumberToken.Value == 7 || tile.TileId == state.Board.NuocLonTileId)
            {
                continue;
            }

            foreach (string vid in state.Board.Topology.TileVertices[tile.TileId])
            {
                if (state.Board.Buildings.TryGetValue(vid, out Building? b) && b.OwnerId == playerId)
                {
                    int tok = tile.NumberToken.Value;
                    scores[tok] = scores.GetValueOrDefault(tok) + b.GetProductionYield();
                }
            }
        }

        return scores.Count > 0
            ? scores.OrderByDescending(kv => kv.Value).First().Key
            : 6;
    }
}

public sealed record DiscardCardsActionDto(
    IReadOnlyDictionary<string, int>? Raw = null,
    IReadOnlyDictionary<string, int>? Goods = null) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        var rawDict = new Dictionary<ResourceType, int>();
        if (Raw is not null)
        {
            foreach ((string key, int qty) in Raw)
            {
                if (qty > 0 && Enum.TryParse<ResourceType>(key, ignoreCase: true, out ResourceType r))
                {
                    rawDict[r] = rawDict.GetValueOrDefault(r) + qty;
                }
            }
        }

        var goodsDict = new Dictionary<GoodsType, int>();
        if (Goods is not null)
        {
            foreach ((string key, int qty) in Goods)
            {
                if (qty > 0 && Enum.TryParse<GoodsType>(key, ignoreCase: true, out GoodsType g))
                {
                    goodsDict[g] = goodsDict.GetValueOrDefault(g) + qty;
                }
            }
        }

        return new DiscardCardsAction(playerId, rawDict, goodsDict.Count > 0 ? goodsDict : null);
    }
}

public sealed record MoveNuocLonActionDto(string HexId) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new MoveNuocLonAction(playerId, HexId);
}

public sealed record ProposeTradeActionDto(
    string? ToPlayerId,
    IReadOnlyDictionary<string, int>? Give,
    IReadOnlyDictionary<string, int>? Want) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        (Dictionary<ResourceType, int> giveRaw, Dictionary<GoodsType, int> giveGoods) = SplitCardMap(Give);
        (Dictionary<ResourceType, int> wantRaw, Dictionary<GoodsType, int> wantGoods) = SplitCardMap(Want);
        return new ProposeTradeAction(playerId, ToPlayerId, giveRaw, giveGoods, wantRaw, wantGoods);
    }
}

public sealed record AcceptTradeActionDto(string OfferId) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new RespondTradeAction(playerId, OfferId, Accept: true);
}

public sealed record DeclineTradeActionDto(string OfferId) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new RespondTradeAction(playerId, OfferId, Accept: false);
}

public sealed record BankTradeActionDto(
    ResourceType GiveResource,
    int GiveAmount,
    ResourceType WantResource) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new BankTradeAction(playerId, GiveResource, WantResource);
}

public sealed record ConvertLuxuryActionDto(
    GoodsType GiveGoods,
    IReadOnlyList<ResourceType> WantResources) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state)
    {
        var receive = new Dictionary<ResourceType, int>();
        if (WantResources is not null)
        {
            foreach (ResourceType res in WantResources)
            {
                receive[res] = receive.GetValueOrDefault(res) + 1;
            }
        }

        return new LuxuryTradeAction(playerId, GiveGoods, receive);
    }
}

public sealed record ChoPhienTradeActionDto(
    ResourceType GiveResource,
    ResourceType WantResource) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new ChoPhienMarketTradeAction(playerId, GiveResource, WantResource);
}

public sealed record EndPhaseActionDto : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        state.TurnState.Phase == TurnPhase.ChoPhienFreeTrade
            ? new EndChoPhienFreeTradeAction(playerId)
            : new EndPhaseAction(playerId);
}

public sealed record SetAwayActionDto(
    bool IsAway,
    bool EnableBotTakeover = false) : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new SetAwayAction(playerId, IsAway, EnableBotTakeover);
}

public sealed record AbandonActionDto : ClientGameActionDto
{
    public override GameAction ToDomainAction(string playerId, GameState state) =>
        new AbandonAction(playerId);
}

public sealed record SendChatActionDto(string Message) : ClientGameActionDto
{
    public override bool IsChatAction => true;

    public override string ExtractChatMessage() => Message ?? string.Empty;

    public override GameAction ToDomainAction(string playerId, GameState state) =>
        throw new InvalidMoveException(ErrorCode.InvalidAction, "Chat messages are handled outside GameEngine.");
}
