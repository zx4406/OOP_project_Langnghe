using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Engine.Handlers;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine;

public sealed record LegalActionSummary(
    bool CanRollDice,
    bool CanEndPhase,
    bool CanOpenTrade,
    bool CanBuildRoad,
    bool CanBuildBoat,
    bool CanBuildNha,
    bool CanUpgradeDinh,
    bool CanAttachXuongNghe,
    bool CanBuildDike,
    bool CanBuyHuongUoc,
    IReadOnlyList<GoodsType> CraftableGoods,
    IReadOnlyList<string> LegalVertexIds,
    IReadOnlyList<string> LegalRoadEdgeIds,
    IReadOnlyList<string> LegalBoatEdgeIds,
    IReadOnlyList<string> LegalDikeHexIds,
    IReadOnlyList<string> LegalNuocLonHexIds,
    IReadOnlyList<string> LegalUpgradeVertexIds,
    IReadOnlyList<string> LegalXuongNgheVertexIds);

/// <summary>
/// Generates strictly legal GameActions (including parameterized PlayHuongUocAction candidates)
/// and UI-ready LegalActionSummary for a specific player.
/// </summary>
public sealed class LegalActionGenerator
{
    public IReadOnlyList<GameAction> Generate(GameState state, string playerId)
    {
        ArgumentNullException.ThrowIfNull(state);
        Player player = state.GetPlayer(playerId);

        if (state.TurnState.Phase == TurnPhase.Finished || player.IsAbandoned || player.Presence == PlayerPresence.TemporarilyAway)
        {
            return [];
        }

        var actions = new List<GameAction>();
        TurnPhase phase = state.TurnState.Phase;
        bool isCurrent = state.GetCurrentPlayer().Id == playerId;

        switch (phase)
        {
            case TurnPhase.RollFirstPlayer:
                if (state.TurnState.PendingPlayers.Contains(playerId))
                {
                    actions.Add(new RollFirstPlayerAction(playerId));
                }

                break;

            case TurnPhase.Setup:
                if (!isCurrent) break;
                if (!state.TurnState.ExpectingSetupRoad)
                {
                    foreach (string vid in state.Board.Topology.Vertices.Keys.OrderBy(k => k, StringComparer.Ordinal))
                    {
                        if (state.Board.CanPlaceNha(vid, playerId, isSetup: true))
                        {
                            actions.Add(new SetupPlaceNhaAction(playerId, vid));
                        }
                    }
                }
                else if (state.TurnState.PendingSetupAnchorVertexId is string anchor)
                {
                    foreach (string eid in state.Board.Topology.Vertices[anchor].AdjacentEdgeIds)
                    {
                        if (state.Board.CanPlacePathPiece(new Road(eid, playerId), isSetup: true, anchor))
                        {
                            actions.Add(new SetupPlaceRoadAction(playerId, eid));
                        }
                    }
                }

                break;

            case TurnPhase.RollDice:
                if (!isCurrent) break;
                actions.Add(new RollDiceAction(playerId));
                AppendPlayableHuongUocActions(state, player, actions);
                break;

            case TurnPhase.NuocLonDiscard:
                if (state.TurnState.PendingPlayers.Contains(playerId))
                {
                    int limit = DiceRollHandler.GetHandDiscardLimit(state, player);
                    int required = NuocLonHandler.ComputeRequiredDiscardCount(player, limit);
                    if (required > 0)
                    {
                        actions.Add(BuildDefaultLegalDiscardAction(player, required));
                    }
                }

                break;

            case TurnPhase.NuocLonMove:
                if (!isCurrent) break;
                foreach (string tid in state.Board.Tiles.Keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    if (state.Board.CanMoveNuocLon(tid))
                    {
                        actions.Add(new MoveNuocLonAction(playerId, tid));
                    }
                }

                break;

            case TurnPhase.Trade:
                if (isCurrent)
                {
                    actions.Add(new EndPhaseAction(playerId));
                    AppendBankAndLuxuryTrades(state, player, actions);
                    AppendPlayableHuongUocActions(state, player, actions);
                }
                else
                {
                    AppendTradeResponses(state, player, actions);
                }

                break;

            case TurnPhase.BuildAndAction:
                if (!isCurrent) break;
                actions.Add(new EndPhaseAction(playerId));
                AppendBuildAndCraftActions(state, player, actions);
                AppendPlayableHuongUocActions(state, player, actions);
                break;

            case TurnPhase.ChoPhienMarket:
                if (!isCurrent) break;
                actions.Add(new EndPhaseAction(playerId));
                int maxTrades = ChoPhienHandler.GetMaxMarketTrades(state, player);
                if (player.ChoPhienMarketTradesUsed < maxTrades)
                {
                    int ratio = state.Config.ChoPhienMarketRatio;
                    foreach (ResourceType give in Enum.GetValues<ResourceType>())
                    {
                        if (player.Hand.GetRaw(give) < ratio) continue;
                        foreach (ResourceType recv in Enum.GetValues<ResourceType>())
                        {
                            if (give != recv && state.Bank.HasEnoughRaw(recv, 1))
                            {
                                actions.Add(new ChoPhienMarketTradeAction(playerId, give, recv));
                            }
                        }
                    }
                }

                break;

            case TurnPhase.ChoPhienFreeTrade:
                if (state.TurnState.PendingPlayers.Contains(playerId))
                {
                    actions.Add(new EndChoPhienFreeTradeAction(playerId));
                }

                AppendTradeResponses(state, player, actions);
                break;
        }

        return actions;
    }

    public LegalActionSummary BuildSummary(GameState state, string playerId)
    {
        Player player = state.GetPlayer(playerId);
        TurnPhase phase = state.TurnState.Phase;
        bool isCurrent = state.GetCurrentPlayer().Id == playerId;

        if (phase == TurnPhase.Finished || player.IsAbandoned || player.Presence == PlayerPresence.TemporarilyAway)
        {
            return EmptySummary();
        }

        var legalVertices = new List<string>();
        var legalRoadEdges = new List<string>();
        var legalBoatEdges = new List<string>();
        var legalDikeHexes = new List<string>();
        var legalNuocLonHexes = new List<string>();
        var legalUpgradeVertices = new List<string>();
        var legalXuongNgheVertices = new List<string>();
        var craftableGoods = new HashSet<GoodsType>();

        bool canRollDice = (phase == TurnPhase.RollDice && isCurrent) ||
                           (phase == TurnPhase.RollFirstPlayer && state.TurnState.PendingPlayers.Contains(playerId));
        bool canEndPhase = (isCurrent && phase is TurnPhase.Trade or TurnPhase.BuildAndAction or TurnPhase.ChoPhienMarket) ||
                           (phase == TurnPhase.ChoPhienFreeTrade && state.TurnState.PendingPlayers.Contains(playerId));
        bool canOpenTrade = (isCurrent && phase is TurnPhase.Trade or TurnPhase.ChoPhienMarket) ||
                            phase == TurnPhase.ChoPhienFreeTrade;

        if (phase == TurnPhase.Setup && isCurrent)
        {
            if (!state.TurnState.ExpectingSetupRoad)
            {
                legalVertices.AddRange(state.Board.Topology.Vertices.Keys
                    .Where(v => state.Board.CanPlaceNha(v, playerId, isSetup: true)));
            }
            else if (state.TurnState.PendingSetupAnchorVertexId is string anchor)
            {
                legalRoadEdges.AddRange(state.Board.Topology.Vertices[anchor].AdjacentEdgeIds
                    .Where(e => state.Board.CanPlacePathPiece(new Road(e, playerId), isSetup: true, anchor)));
            }
        }

        if (phase == TurnPhase.NuocLonMove && isCurrent)
        {
            legalNuocLonHexes.AddRange(state.Board.Tiles.Keys.Where(tid => state.Board.CanMoveNuocLon(tid)));
        }

        bool canBuildRoad = false;
        bool canBuildBoat = false;
        bool canBuildNha = false;
        bool canUpgradeDinh = false;
        bool canAttachXuongNghe = false;
        bool canBuildDike = false;
        bool canBuyHuongUoc = false;

        if (phase == TurnPhase.BuildAndAction && isCurrent)
        {
            int gVal = state.Config.GoodsBuildValue;

            if (player.GetStock(PieceStockType.Road) > 0 && player.Hand.CanAffordCost(state.Config.Costs.Road, gVal))
            {
                legalRoadEdges.AddRange(state.Board.Topology.Edges.Keys
                    .Where(eid => state.Board.CanPlacePathPiece(new Road(eid, playerId), isSetup: false)));
                canBuildRoad = legalRoadEdges.Count > 0;
            }

            IReadOnlyDictionary<ResourceType, int> boatCost = state.Board.PlayerHasDinhBenefit(playerId, DinhBenefit.BenThuyen)
                ? state.Config.Costs.BoatWithBenThuyen
                : state.Config.Costs.Boat;
            if (player.GetStock(PieceStockType.Boat) > 0 && player.Hand.CanAffordCost(boatCost, gVal))
            {
                legalBoatEdges.AddRange(state.Board.RiverEdgeIds
                    .Where(eid => state.Board.CanPlacePathPiece(new Boat(eid, playerId), isSetup: false)));
                canBuildBoat = legalBoatEdges.Count > 0;
            }

            if (player.GetStock(PieceStockType.Nha) > 0 && player.Hand.CanAffordCost(state.Config.Costs.Nha, gVal))
            {
                legalVertices.AddRange(state.Board.Topology.Vertices.Keys
                    .Where(vid => state.Board.CanPlaceNha(vid, playerId, isSetup: false)));
                canBuildNha = legalVertices.Count > 0;
            }

            if (player.GetStock(PieceStockType.Dinh) > 0 && player.Hand.CanAffordCost(state.Config.Costs.Dinh, gVal))
            {
                legalUpgradeVertices.AddRange(state.Board.GetBuildingsOwnedBy(playerId)
                    .Where(b => b.CanUpgradeToDinh)
                    .Select(b => b.VertexId));
                canUpgradeDinh = legalUpgradeVertices.Count > 0;
            }

            IReadOnlyDictionary<ResourceType, int> xuongCost = player.Clan.GetXuongNgheCost(state.Config);
            if (player.GetStock(PieceStockType.XuongNghe) > 0 && player.Hand.CanAffordCost(xuongCost, gVal))
            {
                legalXuongNgheVertices.AddRange(state.Board.GetBuildingsOwnedBy(playerId)
                    .Where(b => !b.HasXuongNghe)
                    .Select(b => b.VertexId));
                canAttachXuongNghe = legalXuongNgheVertices.Count > 0;
            }

            bool hasUnusedXuongNghe = state.Board.GetBuildingsOwnedBy(playerId)
                .Any(b => b.HasXuongNghe && !b.XuongNgheUsedThisTurn);
            if (hasUnusedXuongNghe)
            {
                foreach (GoodsType g in Enum.GetValues<GoodsType>())
                {
                    if (player.Hand.GetRaw(g.GetCraftInputResource()) >= 2 && state.Bank.HasEnoughGoods(g, 1))
                    {
                        craftableGoods.Add(g);
                    }
                }
            }

            if (player.GetStock(PieceStockType.Dike) > 0 && player.Hand.CanAffordCost(state.Config.Costs.Dike, gVal))
            {
                legalDikeHexes.AddRange(state.Board.Tiles.Keys
                    .Where(tid => state.Board.CanPlaceDike(tid, playerId)));
                canBuildDike = legalDikeHexes.Count > 0;
            }

            canBuyHuongUoc = !state.HuongUocDeck.IsEmpty &&
                             player.Hand.CanAffordCost(state.Config.Costs.HuongUoc, gVal);
        }

        // Populate free target lists for playable HuongUoc cards (TuanPhu, DapDeKhan, MoDuong)
        // without flipping paid canBuild* booleans.
        if (isCurrent &&
            phase is TurnPhase.RollDice or TurnPhase.Trade or TurnPhase.BuildAndAction &&
            !player.HuongUocPlayedThisTurn)
        {
            bool hasPlayableTuanPhu = false;
            bool hasPlayableDapDeKhan = false;
            bool hasPlayableMoDuong = false;

            foreach (HuongUocHandEntry entry in player.Hand.HuongUocCards)
            {
                if (entry.DrawnOnTurnNumber == state.TurnState.TurnNumber || entry.Card.IsHiddenVpCard)
                {
                    continue;
                }

                if (entry.Card.Type == HuongUocType.TuanPhu) hasPlayableTuanPhu = true;
                else if (entry.Card.Type == HuongUocType.DapDeKhan) hasPlayableDapDeKhan = true;
                else if (entry.Card.Type == HuongUocType.MoDuong) hasPlayableMoDuong = true;
            }

            if (hasPlayableTuanPhu && legalNuocLonHexes.Count == 0)
            {
                legalNuocLonHexes.AddRange(state.Board.Tiles.Keys
                    .Where(tid => state.Board.CanMoveNuocLon(tid)));
            }

            if (hasPlayableDapDeKhan && player.GetStock(PieceStockType.Dike) > 0 && legalDikeHexes.Count == 0)
            {
                legalDikeHexes.AddRange(state.Board.Tiles.Keys
                    .Where(tid => state.Board.CanPlaceDike(tid, playerId)));
            }

            if (hasPlayableMoDuong)
            {
                if (player.GetStock(PieceStockType.Road) > 0 && legalRoadEdges.Count == 0)
                {
                    legalRoadEdges.AddRange(state.Board.Topology.Edges.Keys
                        .Where(eid => state.Board.CanPlacePathPiece(new Road(eid, playerId), isSetup: false)));
                }

                if (player.GetStock(PieceStockType.Boat) > 0 && legalBoatEdges.Count == 0)
                {
                    legalBoatEdges.AddRange(state.Board.RiverEdgeIds
                        .Where(eid => state.Board.CanPlacePathPiece(new Boat(eid, playerId), isSetup: false)));
                }
            }
        }

        return new LegalActionSummary(
            CanRollDice: canRollDice,
            CanEndPhase: canEndPhase,
            CanOpenTrade: canOpenTrade,
            CanBuildRoad: canBuildRoad,
            CanBuildBoat: canBuildBoat,
            CanBuildNha: canBuildNha,
            CanUpgradeDinh: canUpgradeDinh,
            CanAttachXuongNghe: canAttachXuongNghe,
            CanBuildDike: canBuildDike,
            CanBuyHuongUoc: canBuyHuongUoc,
            CraftableGoods: craftableGoods.ToArray(),
            LegalVertexIds: legalVertices,
            LegalRoadEdgeIds: legalRoadEdges,
            LegalBoatEdgeIds: legalBoatEdges,
            LegalDikeHexIds: legalDikeHexes,
            LegalNuocLonHexIds: legalNuocLonHexes,
            LegalUpgradeVertexIds: legalUpgradeVertices,
            LegalXuongNgheVertexIds: legalXuongNgheVertices);
    }

    private static LegalActionSummary EmptySummary() => new(
        false, false, false, false, false, false, false, false, false, false,
        [], [], [], [], [], [], [], []);

    private static void AppendBankAndLuxuryTrades(GameState state, Player player, List<GameAction> actions)
    {
        bool hasChoLang = state.Board.PlayerHasDinhBenefit(player.Id, DinhBenefit.ChoLang);
        int ratio = player.Clan.GetMarketTradeRatio(state.Config, hasChoLang);

        foreach (ResourceType give in Enum.GetValues<ResourceType>())
        {
            if (player.Hand.GetRaw(give) < ratio) continue;
            foreach (ResourceType recv in Enum.GetValues<ResourceType>())
            {
                if (give != recv && state.Bank.HasEnoughRaw(recv, 1))
                {
                    actions.Add(new BankTradeAction(player.Id, give, recv));
                }
            }
        }

        foreach (GoodsType goods in Enum.GetValues<GoodsType>())
        {
            if (player.Hand.GetGoods(goods) < 1) continue;
            foreach (ResourceType recv in Enum.GetValues<ResourceType>())
            {
                if (state.Bank.HasEnoughRaw(recv, state.Config.GoodsMarketValue))
                {
                    actions.Add(new LuxuryTradeAction(
                        player.Id,
                        goods,
                        new Dictionary<ResourceType, int> { [recv] = state.Config.GoodsMarketValue }));
                }
            }
        }
    }

    private static void AppendTradeResponses(GameState state, Player player, List<GameAction> actions)
    {
        foreach (TradeOffer offer in state.TradeOffers)
        {
            if (offer.Status != TradeOfferStatus.Pending || offer.FromPlayerId == player.Id)
                continue;
            if (!string.IsNullOrWhiteSpace(offer.ToPlayerId) && offer.ToPlayerId != player.Id)
                continue;
            if (offer.HasDeclined(player.Id))
                continue;

            actions.Add(new RespondTradeAction(player.Id, offer.Id, Accept: false));

            Player proposer = state.GetPlayer(offer.FromPlayerId);
            if (proposer.Hand.HasRaw(offer.GiveRaw) &&
                proposer.Hand.HasGoods(offer.GiveGoods) &&
                player.Hand.HasRaw(offer.WantRaw) &&
                player.Hand.HasGoods(offer.WantGoods))
            {
                actions.Add(new RespondTradeAction(player.Id, offer.Id, Accept: true));
            }
        }
    }

    private static void AppendBuildAndCraftActions(GameState state, Player player, List<GameAction> actions)
    {
        int gVal = state.Config.GoodsBuildValue;

        if (player.GetStock(PieceStockType.Road) > 0 &&
            TryChooseMinimalLuxuryPayment(player, state.Config.Costs.Road, gVal, out var roadLux))
        {
            foreach (string eid in state.Board.Topology.Edges.Keys)
            {
                if (state.Board.CanPlacePathPiece(new Road(eid, player.Id), isSetup: false))
                {
                    actions.Add(new BuildRoadAction(player.Id, eid, roadLux));
                }
            }
        }

        IReadOnlyDictionary<ResourceType, int> boatCost = state.Board.PlayerHasDinhBenefit(player.Id, DinhBenefit.BenThuyen)
            ? state.Config.Costs.BoatWithBenThuyen
            : state.Config.Costs.Boat;
        if (player.GetStock(PieceStockType.Boat) > 0 &&
            TryChooseMinimalLuxuryPayment(player, boatCost, gVal, out var boatLux))
        {
            foreach (string eid in state.Board.RiverEdgeIds)
            {
                if (state.Board.CanPlacePathPiece(new Boat(eid, player.Id), isSetup: false))
                {
                    actions.Add(new BuildBoatAction(player.Id, eid, boatLux));
                }
            }
        }

        if (player.GetStock(PieceStockType.Nha) > 0 &&
            TryChooseMinimalLuxuryPayment(player, state.Config.Costs.Nha, gVal, out var nhaLux))
        {
            foreach (string vid in state.Board.Topology.Vertices.Keys)
            {
                if (state.Board.CanPlaceNha(vid, player.Id, isSetup: false))
                {
                    actions.Add(new BuildNhaAction(player.Id, vid, nhaLux));
                }
            }
        }

        if (player.GetStock(PieceStockType.Dinh) > 0 &&
            TryChooseMinimalLuxuryPayment(player, state.Config.Costs.Dinh, gVal, out var dinhLux))
        {
            foreach (Building b in state.Board.GetBuildingsOwnedBy(player.Id).Where(b => b.CanUpgradeToDinh))
            {
                foreach (DinhBenefit benefit in Enum.GetValues<DinhBenefit>())
                {
                    actions.Add(new UpgradeDinhAction(player.Id, b.VertexId, benefit, dinhLux));
                }
            }
        }

        IReadOnlyDictionary<ResourceType, int> xuongCost = player.Clan.GetXuongNgheCost(state.Config);
        if (player.GetStock(PieceStockType.XuongNghe) > 0 &&
            TryChooseMinimalLuxuryPayment(player, xuongCost, gVal, out var xuongLux))
        {
            foreach (Building b in state.Board.GetBuildingsOwnedBy(player.Id).Where(b => !b.HasXuongNghe))
            {
                actions.Add(new AttachXuongNgheAction(player.Id, b.VertexId, xuongLux));
            }
        }

        foreach (Building b in state.Board.GetBuildingsOwnedBy(player.Id)
                     .Where(b => b.HasXuongNghe && !b.XuongNgheUsedThisTurn))
        {
            foreach (GoodsType goods in Enum.GetValues<GoodsType>())
            {
                if (player.Hand.GetRaw(goods.GetCraftInputResource()) >= 2 && state.Bank.HasEnoughGoods(goods, 1))
                {
                    actions.Add(new CraftGoodsAction(player.Id, b.VertexId, goods));
                }
            }
        }

        if (player.GetStock(PieceStockType.Dike) > 0 &&
            TryChooseMinimalLuxuryPayment(player, state.Config.Costs.Dike, gVal, out var dikeLux))
        {
            foreach (string tid in state.Board.Tiles.Keys)
            {
                if (state.Board.CanPlaceDike(tid, player.Id))
                {
                    actions.Add(new BuildDikeAction(player.Id, tid, dikeLux));
                }
            }
        }

        if (!state.HuongUocDeck.IsEmpty &&
            TryChooseMinimalLuxuryPayment(player, state.Config.Costs.HuongUoc, gVal, out var cardLux))
        {
            actions.Add(new BuyHuongUocAction(player.Id, cardLux));
        }
    }

    private static void AppendPlayableHuongUocActions(GameState state, Player player, List<GameAction> actions)
    {
        foreach (HuongUocHandEntry entry in player.Hand.HuongUocCards)
        {
            HuongUocCard card = entry.Card;
            if (card.IsHiddenVpCard)
            {
                // Hidden VP cards count automatically for win checks; no need to spam PlayHuongUocAction
                continue;
            }

            if (player.HuongUocPlayedThisTurn || entry.DrawnOnTurnNumber == state.TurnState.TurnNumber)
            {
                continue;
            }

            foreach (PlayHuongUocAction candidate in GenerateCandidatePlaysForCard(state, player, entry))
            {
                if (card.CanPlay(state, player, candidate, out _, out _))
                {
                    actions.Add(candidate);
                }
            }
        }
    }

    private static IEnumerable<PlayHuongUocAction> GenerateCandidatePlaysForCard(
        GameState state,
        Player player,
        HuongUocHandEntry entry)
    {
        switch (entry.Card.Type)
        {
            case HuongUocType.TuanPhu:
                foreach (string tid in state.Board.Tiles.Keys)
                {
                    if (state.Board.CanMoveNuocLon(tid))
                    {
                        yield return new PlayHuongUocAction(player.Id, entry.InstanceId, TargetTileId: tid);
                    }
                }

                break;

            case HuongUocType.DongKhoi:
            case HuongUocType.GiupNhau:
                ResourceType[] avail = Enum.GetValues<ResourceType>()
                    .Where(r => state.Bank.HasEnoughRaw(r, 1))
                    .ToArray();
                foreach (ResourceType r1 in avail)
                {
                    foreach (ResourceType r2 in avail)
                    {
                        if (r1 == r2 && !state.Bank.HasEnoughRaw(r1, 2)) continue;
                        yield return new PlayHuongUocAction(player.Id, entry.InstanceId, ChosenResources: [r1, r2]);
                    }
                }

                break;

            case HuongUocType.KhuyenHoc:
                if (!state.HuongUocDeck.IsEmpty)
                {
                    yield return new PlayHuongUocAction(player.Id, entry.InstanceId);
                }

                break;

            case HuongUocType.MoDuong:
            {
                List<string> legalFirstEdges = FindAllLegalPathEdges(state.Board, player);
                foreach (string e1 in legalFirstEdges.Take(8))
                {
                    Board sim = state.Board.Clone();
                    PathPiece p1 = sim.IsRiverEdge(e1) ? new Boat(e1, player.Id) : new Road(e1, player.Id);
                    sim.PlacePathPiece(p1, isSetup: false);
                    List<string> legalSecond = FindAllLegalPathEdges(sim, player,
                        roadsLeft: player.GetStock(PieceStockType.Road) - p1.RoadCountContribution,
                        boatsLeft: player.GetStock(PieceStockType.Boat) - p1.BoatCountContribution);

                    if (legalSecond.Count > 0)
                    {
                        yield return new PlayHuongUocAction(player.Id, entry.InstanceId, TargetEdgeIds: [e1, legalSecond[0]]);
                    }
                    else
                    {
                        yield return new PlayHuongUocAction(player.Id, entry.InstanceId, TargetEdgeIds: [e1]);
                    }
                }

                break;
            }

            case HuongUocType.DapDeKhan:
            {
                List<string> legalDikes = state.Board.Tiles.Keys
                    .Where(tid => state.Board.CanPlaceDike(tid, player.Id))
                    .ToList();
                int stock = player.GetStock(PieceStockType.Dike);
                if (legalDikes.Count >= 2 && stock >= 2)
                {
                    yield return new PlayHuongUocAction(player.Id, entry.InstanceId, TargetTileIds: [legalDikes[0], legalDikes[1]]);
                }
                else if (legalDikes.Count >= 1 && stock >= 1)
                {
                    yield return new PlayHuongUocAction(player.Id, entry.InstanceId, TargetTileIds: [legalDikes[0]]);
                }

                break;
            }

            case HuongUocType.ThuMua:
                foreach (ResourceType res in Enum.GetValues<ResourceType>())
                {
                    yield return new PlayHuongUocAction(player.Id, entry.InstanceId, ChosenResources: [res]);
                }

                break;

            case HuongUocType.MuaVang:
                foreach (int num in new[] { 6, 8, 5, 9, 4, 10, 3, 11, 2, 12 })
                {
                    yield return new PlayHuongUocAction(player.Id, entry.InstanceId, ChosenNumber: num);
                }

                break;

            default:
                yield return new PlayHuongUocAction(player.Id, entry.InstanceId);
                break;
        }
    }

    private static List<string> FindAllLegalPathEdges(Board board, Player player, int? roadsLeft = null, int? boatsLeft = null)
    {
        int rStock = roadsLeft ?? player.GetStock(PieceStockType.Road);
        int bStock = boatsLeft ?? player.GetStock(PieceStockType.Boat);
        var result = new List<string>();

        foreach (string eid in board.Topology.Edges.Keys)
        {
            bool isRiver = board.IsRiverEdge(eid);
            if (isRiver && bStock > 0 && board.CanPlacePathPiece(new Boat(eid, player.Id), isSetup: false))
            {
                result.Add(eid);
            }
            else if (!isRiver && rStock > 0 && board.CanPlacePathPiece(new Road(eid, player.Id), isSetup: false))
            {
                result.Add(eid);
            }
        }

        return result;
    }

    private static DiscardCardsAction BuildDefaultLegalDiscardAction(Player player, int required)
    {
        var raw = new Dictionary<ResourceType, int>();
        var goods = new Dictionary<GoodsType, int>();
        int remaining = required;

        ResourceType[] order = player.Clan.IsFishImmuneToNuocLonDiscard()
            ? [ResourceType.Lua, ResourceType.Tre, ResourceType.Gom, ResourceType.To]
            : [ResourceType.Ca, ResourceType.Lua, ResourceType.Tre, ResourceType.Gom, ResourceType.To];

        foreach (ResourceType res in order)
        {
            if (remaining <= 0) break;
            int take = Math.Min(player.Hand.GetRaw(res), remaining);
            if (take > 0)
            {
                raw[res] = take;
                remaining -= take;
            }
        }

        foreach (GoodsType g in Enum.GetValues<GoodsType>())
        {
            if (remaining <= 0) break;
            int take = Math.Min(player.Hand.GetGoods(g), remaining);
            if (take > 0)
            {
                goods[g] = take;
                remaining -= take;
            }
        }

        return new DiscardCardsAction(player.Id, raw, goods.Count > 0 ? goods : null);
    }

    private static bool TryChooseMinimalLuxuryPayment(
        Player player,
        IReadOnlyDictionary<ResourceType, int> rawCost,
        int goodsBuildValue,
        out IReadOnlyDictionary<GoodsType, int>? luxuryPayment)
    {
        int deficit = 0;
        foreach ((ResourceType res, int needed) in rawCost)
        {
            int have = player.Hand.GetRaw(res);
            if (have < needed)
            {
                deficit += needed - have;
            }
        }

        if (deficit == 0)
        {
            luxuryPayment = null;
            return true;
        }

        int goodsNeeded = (int)Math.Ceiling(deficit / (double)goodsBuildValue);
        if (player.Hand.CountGoods() < goodsNeeded)
        {
            luxuryPayment = null;
            return false;
        }

        var chosen = new Dictionary<GoodsType, int>();
        int remaining = goodsNeeded;
        foreach (GoodsType g in Enum.GetValues<GoodsType>())
        {
            if (remaining <= 0) break;
            int take = Math.Min(player.Hand.GetGoods(g), remaining);
            if (take > 0)
            {
                chosen[g] = take;
                remaining -= take;
            }
        }

        luxuryPayment = chosen;
        return remaining == 0;
    }
}
