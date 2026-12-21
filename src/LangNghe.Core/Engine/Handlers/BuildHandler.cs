using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine.Handlers;

/// <summary>
/// Handles all BuildAndAction commands: Road, Boat, Nha, Dinh upgrade, XuongNghe,
/// CraftGoods (with TamTang bonus & Mam counter), Dike, and BuyHuongUoc.
/// </summary>
public sealed class BuildHandler : IActionHandler
{
    private readonly Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>> _dispatch;

    public BuildHandler()
    {
        _dispatch = new Dictionary<Type, Func<GameState, GameAction, IReadOnlyList<GameEvent>>>
        {
            [typeof(BuildRoadAction)] = (s, a) => HandleBuildRoad(s, (BuildRoadAction)a),
            [typeof(BuildBoatAction)] = (s, a) => HandleBuildBoat(s, (BuildBoatAction)a),
            [typeof(BuildNhaAction)] = (s, a) => HandleBuildNha(s, (BuildNhaAction)a),
            [typeof(UpgradeDinhAction)] = (s, a) => HandleUpgradeDinh(s, (UpgradeDinhAction)a),
            [typeof(AttachXuongNgheAction)] = (s, a) => HandleAttachXuongNghe(s, (AttachXuongNgheAction)a),
            [typeof(CraftGoodsAction)] = (s, a) => HandleCraftGoods(s, (CraftGoodsAction)a),
            [typeof(BuildDikeAction)] = (s, a) => HandleBuildDike(s, (BuildDikeAction)a),
            [typeof(BuyHuongUocAction)] = (s, a) => HandleBuyHuongUoc(s, (BuyHuongUocAction)a)
        };
    }

    public IReadOnlyCollection<Type> SupportedActionTypes => _dispatch.Keys;

    public IReadOnlyList<GameEvent> Handle(GameState state, GameAction action) =>
        _dispatch[action.GetType()](state, action);

    private static Player EnsureBuildPhaseActivePlayer(GameState state, string playerId)
    {
        if (state.TurnState.Phase != TurnPhase.BuildAndAction)
            throw new InvalidMoveException(ErrorCode.InvalidPhase, "Building and crafting are only valid in BuildAndAction phase.");

        Player current = state.GetCurrentPlayer();
        if (current.Id != playerId)
            throw new InvalidMoveException(ErrorCode.NotYourTurn, $"It is {current.Id}'s turn to build.");

        return current;
    }

    private static IReadOnlyList<GameEvent> HandleBuildRoad(GameState state, BuildRoadAction action)
    {
        Player current = EnsureBuildPhaseActivePlayer(state, action.PlayerId);
        if (current.GetStock(PieceStockType.Road) <= 0)
            throw new InvalidMoveException(ErrorCode.InsufficientStock, "No Road stock remaining.");

        var road = new Road(action.EdgeId, current.Id);
        // Validate placement on cloned check before charging resources
        if (!state.Board.CanPlacePathPiece(road, isSetup: false))
        {
            state.Board.PlacePathPiece(road, isSetup: false);
        }

        current.PayBuildCost(state.Config.Costs.Road, action.LuxuryPayment, state.Config.GoodsBuildValue, state.Bank);
        current.ConsumeStock(PieceStockType.Road);
        state.Board.PlacePathPiece(road, isSetup: false);

        return
        [
            state.CreateEvent(
                EventCode.RoadBuilt,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string> { ["edgeId"] = action.EdgeId })
        ];
    }

    private static IReadOnlyList<GameEvent> HandleBuildBoat(GameState state, BuildBoatAction action)
    {
        Player current = EnsureBuildPhaseActivePlayer(state, action.PlayerId);
        if (current.GetStock(PieceStockType.Boat) <= 0)
            throw new InvalidMoveException(ErrorCode.InsufficientStock, "No Boat stock remaining.");

        var boat = new Boat(action.EdgeId, current.Id);
        if (!state.Board.CanPlacePathPiece(boat, isSetup: false))
        {
            state.Board.PlacePathPiece(boat, isSetup: false);
        }

        IReadOnlyDictionary<ResourceType, int> boatCost = state.Board.PlayerHasDinhBenefit(current.Id, DinhBenefit.BenThuyen)
            ? state.Config.Costs.BoatWithBenThuyen
            : state.Config.Costs.Boat;

        current.PayBuildCost(boatCost, action.LuxuryPayment, state.Config.GoodsBuildValue, state.Bank);
        current.ConsumeStock(PieceStockType.Boat);
        state.Board.PlacePathPiece(boat, isSetup: false);

        return
        [
            state.CreateEvent(
                EventCode.BoatBuilt,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string> { ["edgeId"] = action.EdgeId })
        ];
    }

    private static IReadOnlyList<GameEvent> HandleBuildNha(GameState state, BuildNhaAction action)
    {
        Player current = EnsureBuildPhaseActivePlayer(state, action.PlayerId);
        if (current.GetStock(PieceStockType.Nha) <= 0)
            throw new InvalidMoveException(ErrorCode.InsufficientStock, "No Nha stock remaining.");

        var nha = new Nha(action.VertexId, current.Id);
        if (!state.Board.CanPlaceNha(action.VertexId, current.Id, isSetup: false))
        {
            state.Board.PlaceBuilding(nha, isSetup: false);
        }

        current.PayBuildCost(state.Config.Costs.Nha, action.LuxuryPayment, state.Config.GoodsBuildValue, state.Bank);
        current.ConsumeStock(PieceStockType.Nha);
        state.Board.PlaceBuilding(nha, isSetup: false);

        return
        [
            state.CreateEvent(
                EventCode.NhaBuilt,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string> { ["vertexId"] = action.VertexId })
        ];
    }

    private static IReadOnlyList<GameEvent> HandleUpgradeDinh(GameState state, UpgradeDinhAction action)
    {
        Player current = EnsureBuildPhaseActivePlayer(state, action.PlayerId);
        if (current.GetStock(PieceStockType.Dinh) <= 0)
            throw new InvalidMoveException(ErrorCode.InsufficientStock, "No Dinh stock remaining.");

        if (!state.Board.Buildings.TryGetValue(action.VertexId, out Building? existing))
            throw new InvalidMoveException(ErrorCode.InvalidVertex, $"No building at {action.VertexId}.");
        if (existing.OwnerId != current.Id)
            throw new InvalidMoveException(ErrorCode.BuildingNotOwned, $"Building at {action.VertexId} is not owned by {current.Id}.");
        if (!existing.CanUpgradeToDinh)
            throw new InvalidMoveException(ErrorCode.BuildingAlreadyDinh, $"Building at {action.VertexId} is already a Dinh.");

        current.PayBuildCost(state.Config.Costs.Dinh, action.LuxuryPayment, state.Config.GoodsBuildValue, state.Bank);
        current.ConsumeStock(PieceStockType.Dinh);
        // GDD Section 6: Upgrading Nha to Dinh returns the Nha piece to player stock!
        current.ReturnNhaToStock();
        state.Board.UpgradeToDinh(action.VertexId, current.Id, action.Benefit);

        return
        [
            state.CreateEvent(
                EventCode.DinhUpgraded,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["vertexId"] = action.VertexId,
                    ["benefit"] = action.Benefit.ToString()
                })
        ];
    }

    private static IReadOnlyList<GameEvent> HandleAttachXuongNghe(GameState state, AttachXuongNgheAction action)
    {
        Player current = EnsureBuildPhaseActivePlayer(state, action.PlayerId);
        if (current.GetStock(PieceStockType.XuongNghe) <= 0)
            throw new InvalidMoveException(ErrorCode.InsufficientStock, "No XuongNghe stock remaining.");

        if (!state.Board.Buildings.TryGetValue(action.VertexId, out Building? building))
            throw new InvalidMoveException(ErrorCode.InvalidVertex, $"No building at {action.VertexId}.");
        if (building.OwnerId != current.Id)
            throw new InvalidMoveException(ErrorCode.BuildingNotOwned, $"Building at {action.VertexId} is not owned by {current.Id}.");
        if (building.HasXuongNghe)
            throw new InvalidMoveException(ErrorCode.XuongNgheAlreadyAttached, $"Building at {action.VertexId} already has a XuongNghe.");

        IReadOnlyDictionary<ResourceType, int> cost = current.Clan.GetXuongNgheCost(state.Config);
        current.PayBuildCost(cost, action.LuxuryPayment, state.Config.GoodsBuildValue, state.Bank);
        current.ConsumeStock(PieceStockType.XuongNghe);
        state.Board.AttachXuongNghe(action.VertexId, current.Id);

        return
        [
            state.CreateEvent(
                EventCode.XuongNgheAttached,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string> { ["vertexId"] = action.VertexId })
        ];
    }

    private static IReadOnlyList<GameEvent> HandleCraftGoods(GameState state, CraftGoodsAction action)
    {
        Player current = EnsureBuildPhaseActivePlayer(state, action.PlayerId);

        if (!state.Board.Buildings.TryGetValue(action.BuildingVertexId, out Building? building))
            throw new InvalidMoveException(ErrorCode.InvalidVertex, $"No building at {action.BuildingVertexId}.");
        if (building.OwnerId != current.Id)
            throw new InvalidMoveException(ErrorCode.BuildingNotOwned, $"Building at {action.BuildingVertexId} is not owned by {current.Id}.");
        if (!building.HasXuongNghe)
            throw new InvalidMoveException(ErrorCode.NoXuongNghe, $"Building at {action.BuildingVertexId} has no XuongNghe.");
        if (building.XuongNgheUsedThisTurn)
            throw new InvalidMoveException(ErrorCode.XuongNgheAlreadyUsed, $"XuongNghe at {action.BuildingVertexId} was already used this turn.");

        ResourceType inputRes = action.GoodsType.GetCraftInputResource();
        if (current.Hand.GetRaw(inputRes) < 2)
            throw new InvalidMoveException(ErrorCode.InsufficientResources, $"Need 2 {inputRes} to craft {action.GoodsType}.");
        if (!state.Bank.HasEnoughGoods(action.GoodsType, 1))
            throw new InvalidMoveException(ErrorCode.InsufficientBankSupply, $"Bank is out of {action.GoodsType}.");

        current.PayRaw(inputRes, 2, state.Bank);
        current.ReceiveGoods(action.GoodsType, 1, state.Bank);
        building.UseXuongNghe();

        if (action.GoodsType == GoodsType.Mam)
        {
            current.RecordMamCrafted();
        }

        int bonusToGranted = 0;
        if (action.GoodsType == GoodsType.LuaSilk)
        {
            int bonus = current.Clan.GetSilkCraftBonusTo();
            if (bonus > 0 && state.Bank.HasEnoughRaw(ResourceType.To, bonus))
            {
                current.ReceiveRaw(ResourceType.To, bonus, state.Bank);
                bonusToGranted = bonus;
            }
        }

        return
        [
            state.CreateEvent(
                EventCode.GoodsCrafted,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["vertexId"] = action.BuildingVertexId,
                    ["goods"] = action.GoodsType.ToString(),
                    ["bonusTo"] = bonusToGranted.ToString()
                })
        ];
    }

    private static IReadOnlyList<GameEvent> HandleBuildDike(GameState state, BuildDikeAction action)
    {
        Player current = EnsureBuildPhaseActivePlayer(state, action.PlayerId);
        if (current.GetStock(PieceStockType.Dike) <= 0)
            throw new InvalidMoveException(ErrorCode.InsufficientStock, "No Dike stock remaining.");

        if (!state.Board.CanPlaceDike(action.TileId, current.Id))
        {
            state.Board.PlaceDike(action.TileId, current.Id);
        }

        current.PayBuildCost(state.Config.Costs.Dike, action.LuxuryPayment, state.Config.GoodsBuildValue, state.Bank);
        current.ConsumeStock(PieceStockType.Dike);
        state.Board.PlaceDike(action.TileId, current.Id);
        current.RecordDikeBuilt();

        return
        [
            state.CreateEvent(
                EventCode.DikeBuilt,
                EventVisibility.Public,
                current.Id,
                publicPayload: new Dictionary<string, string> { ["tileId"] = action.TileId })
        ];
    }

    private static IReadOnlyList<GameEvent> HandleBuyHuongUoc(GameState state, BuyHuongUocAction action)
    {
        Player current = EnsureBuildPhaseActivePlayer(state, action.PlayerId);
        if (state.HuongUocDeck.IsEmpty)
            throw new InvalidMoveException(ErrorCode.HuongUocDeckEmpty, "HuongUoc deck is empty.");

        current.PayBuildCost(state.Config.Costs.HuongUoc, action.LuxuryPayment, state.Config.GoodsBuildValue, state.Bank);
        HuongUocCard card = state.HuongUocDeck.Draw();
        string instanceId = state.AllocateCardInstanceId();
        current.Hand.AddHuongUoc(new HuongUocHandEntry(instanceId, card, state.TurnState.TurnNumber));

        return
        [
            state.CreateEvent(
                EventCode.HuongUocBought,
                EventVisibility.PublicWithPrivateDetail,
                current.Id,
                targetPlayerId: current.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["deckRemaining"] = state.HuongUocDeck.Count.ToString()
                },
                privatePayload: new Dictionary<string, string>
                {
                    ["cardInstanceId"] = instanceId,
                    ["cardType"] = card.CardKey
                })
        ];
    }
}
