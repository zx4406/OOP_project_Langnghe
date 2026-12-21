using System.Text.Json.Serialization;
using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Engine;
using LangNghe.Core.Views;

namespace LangNghe.Server.Dtos;

public sealed record HexTileDto(
    string Id,
    int Q,
    int R,
    TileType Type,
    int? NumberToken,
    bool HasNuocLon,
    bool HasDike,
    string? DikeOwnerId);

public sealed record VertexBuildingDto(
    string VertexId,
    string OwnerId,
    string Kind,
    DinhBenefit? DinhBenefit,
    bool HasXuongNghe,
    bool XuongNgheUsedThisTurn);

public sealed record EdgePieceDto(
    string EdgeId,
    string OwnerId,
    string Kind);

public sealed record PlayerStockDto(
    int Roads,
    int Boats,
    int Nhas,
    int Dinhs,
    int XuongNghes,
    int Dikes);

public sealed record VpBreakdownDto(
    int Nha,
    int Dinh,
    int HoiLang,
    int DiemAn,
    int HangQuy);

public sealed record PublicPlayerDto(
    string Id,
    string Name,
    string Color,
    ClanId ClanId,
    bool IsBot,
    string? BotDifficulty,
    PlayerPresence Presence,
    int MissedTurns,
    int PublicVp,
    int TotalRawCards,
    int TotalGoodsCards,
    int TotalHuongUocCards,
    int TuanPhuPlayed,
    int LongestChain,
    IReadOnlyList<DinhBenefit> DinhBenefits,
    PlayerStockDto Stock,
    bool TradeMuted,
    VpBreakdownDto? VpBreakdown);

public sealed record HuongUocHandCardDto(
    string InstanceId,
    HuongUocType Type,
    bool DrawnThisTurn,
    bool IsHiddenVp);

public sealed record PrivateHandDto(
    IReadOnlyDictionary<string, int> Raw,
    int CaFresh,
    int CaSpoiling,
    IReadOnlyDictionary<string, int> Goods,
    IReadOnlyList<HuongUocHandCardDto> HuongUoc);

public sealed record ActiveHoiLangDto(
    HoiLangType Type,
    bool Stealable,
    string? HolderId,
    IReadOnlyDictionary<string, string> ProgressByPlayer);

public sealed record BankSupplyDto(
    IReadOnlyDictionary<string, int> Raw,
    IReadOnlyDictionary<string, int> Goods,
    int HuongUocRemaining);

public sealed record TradeOfferDto(
    string Id,
    string FromPlayerId,
    string? ToPlayerId,
    IReadOnlyDictionary<string, int> Give,
    IReadOnlyDictionary<string, int> Want,
    string Status);

public sealed record GameLogEntryDto(
    string Id,
    int Turn,
    string Timestamp,
    string EventCode,
    string Category,
    string? ActorName,
    string? ActorColor,
    string Message);

public sealed record LegalActionsDto(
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

public sealed record PlayerViewDto(
    string ScenarioId,
    string ScenarioLabel,
    string RoomCode,
    int Round,
    int TurnNumber,
    TurnPhase Phase,
    int PhaseSecondsRemaining,
    int PhaseSecondsTotal,
    string CurrentPlayerId,
    string MyPlayerId,
    int[]? LastDice,
    int ChoPhienMarketTradesLeft,
    int ChoPhienFreeTradeSeconds,
    int BotSpeed,
    IReadOnlyList<HexTileDto> Tiles,
    IReadOnlyList<string> RiverEdgeIds,
    IReadOnlyList<VertexBuildingDto> Buildings,
    IReadOnlyList<EdgePieceDto> Edges,
    IReadOnlyList<PublicPlayerDto> Players,
    PrivateHandDto MyHand,
    BankSupplyDto Bank,
    IReadOnlyList<ActiveHoiLangDto> ActiveHoiLangs,
    IReadOnlyList<TradeOfferDto> TradeOffers,
    IReadOnlyList<GameLogEntryDto> Logs,
    LegalActionsDto LegalActions,
    int DiscardRequiredCount,
    string? PendingDinhUpgradeVertexId,
    string? WinnerId,
    IReadOnlyList<string> PendingPlayers,
    bool ExpectingSetupRoad,
    int VictoryPointsToWin = 10,
    string ConfigName = "default-rules");

public sealed record RoomProjectionContext(
    string RoomCode,
    string RoomName,
    int PhaseSecondsRemaining,
    int PhaseSecondsTotal,
    int ChoPhienFreeTradeSeconds,
    int BotSpeed,
    IReadOnlyDictionary<string, string> BotDifficulties,
    IReadOnlyList<GameLogEntryDto> Logs);

public static class PlayerViewMapper
{
    public static PlayerViewDto ToDto(PlayerView view, RoomProjectionContext context)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(context);

        PublicGameState pub = view.PublicState;

        var tiles = pub.Tiles
            .Select(t => new HexTileDto(
                Id: t.TileId,
                Q: t.Q,
                R: t.R,
                Type: t.TileType,
                NumberToken: t.NumberToken,
                HasNuocLon: t.HasNuocLon,
                HasDike: t.HasDike,
                DikeOwnerId: t.DikeOwnerId))
            .ToArray();

        var buildings = pub.Buildings
            .Select(b => new VertexBuildingDto(
                VertexId: b.VertexId,
                OwnerId: b.OwnerId,
                Kind: b.BuildingKind,
                DinhBenefit: b.Benefit,
                HasXuongNghe: b.HasXuongNghe,
                XuongNgheUsedThisTurn: b.XuongNgheUsedThisTurn))
            .ToArray();

        var edges = pub.PathPieces
            .Select(e => new EdgePieceDto(
                EdgeId: e.EdgeId,
                OwnerId: e.OwnerId,
                Kind: e.PieceKind))
            .ToArray();

        var players = pub.Players
            .Select(p =>
            {
                context.BotDifficulties.TryGetValue(p.Id, out string? diff);
                var stock = new PlayerStockDto(
                    Roads: p.Stock.GetValueOrDefault(PieceStockType.Road),
                    Boats: p.Stock.GetValueOrDefault(PieceStockType.Boat),
                    Nhas: p.Stock.GetValueOrDefault(PieceStockType.Nha),
                    Dinhs: p.Stock.GetValueOrDefault(PieceStockType.Dinh),
                    XuongNghes: p.Stock.GetValueOrDefault(PieceStockType.XuongNghe),
                    Dikes: p.Stock.GetValueOrDefault(PieceStockType.Dike));

                VpBreakdownDto? breakdown = p.RevealedVpBreakdown is null
                    ? null
                    : new VpBreakdownDto(
                        Nha: p.RevealedVpBreakdown.NhaVp,
                        Dinh: p.RevealedVpBreakdown.DinhVp,
                        HoiLang: p.RevealedVpBreakdown.HoiLangVp,
                        DiemAn: p.RevealedVpBreakdown.HiddenVp,
                        HangQuy: p.RevealedVpBreakdown.GoodsVp);

                return new PublicPlayerDto(
                    Id: p.Id,
                    Name: p.Name,
                    Color: p.Color,
                    ClanId: p.ClanId,
                    IsBot: p.IsBot,
                    BotDifficulty: diff,
                    Presence: p.Presence,
                    MissedTurns: p.MissedTurns,
                    PublicVp: p.PublicVp,
                    TotalRawCards: p.TotalRawCards,
                    TotalGoodsCards: p.TotalGoodsCards,
                    TotalHuongUocCards: p.TotalHuongUocCards,
                    TuanPhuPlayed: p.TuanPhuPlayed,
                    LongestChain: p.LongestChain,
                    DinhBenefits: p.DinhBenefits,
                    Stock: stock,
                    TradeMuted: false,
                    VpBreakdown: breakdown);
            })
            .ToArray();

        var myRaw = Enum.GetValues<ResourceType>()
            .ToDictionary(r => r.ToString(), r => view.MyHand.Raw.GetValueOrDefault(r, 0), StringComparer.Ordinal);
        var myGoods = Enum.GetValues<GoodsType>()
            .ToDictionary(g => g.ToString(), g => view.MyHand.Goods.GetValueOrDefault(g, 0), StringComparer.Ordinal);
        var myHuongUoc = view.MyHand.HuongUocCards
            .Select(c => new HuongUocHandCardDto(c.InstanceId, c.Type, c.DrawnThisTurn, c.IsHiddenVp))
            .ToArray();

        var myHand = new PrivateHandDto(
            Raw: myRaw,
            CaFresh: view.MyHand.CaFresh,
            CaSpoiling: view.MyHand.CaSpoiling,
            Goods: myGoods,
            HuongUoc: myHuongUoc);

        var bank = new BankSupplyDto(
            Raw: Enum.GetValues<ResourceType>()
                .ToDictionary(r => r.ToString(), r => pub.Bank.RawSupply.GetValueOrDefault(r, 0), StringComparer.Ordinal),
            Goods: Enum.GetValues<GoodsType>()
                .ToDictionary(g => g.ToString(), g => pub.Bank.GoodsSupply.GetValueOrDefault(g, 0), StringComparer.Ordinal),
            HuongUocRemaining: pub.Bank.HuongUocRemaining);

        var hoiLangs = pub.ActiveHoiLangs
            .Select(h => new ActiveHoiLangDto(
                Type: h.Type,
                Stealable: h.StealAllowed,
                HolderId: h.HolderPlayerId,
                ProgressByPlayer: h.ProgressByPlayer))
            .ToArray();

        var tradeOffers = pub.TradeOffers
            .Select(o =>
            {
                var give = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach ((ResourceType r, int qty) in o.GiveRaw)
                {
                    if (qty > 0) give[r.ToString()] = qty;
                }

                foreach ((GoodsType g, int qty) in o.GiveGoods)
                {
                    if (qty > 0) give[g.ToString()] = qty;
                }

                var want = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach ((ResourceType r, int qty) in o.WantRaw)
                {
                    if (qty > 0) want[r.ToString()] = qty;
                }

                foreach ((GoodsType g, int qty) in o.WantGoods)
                {
                    if (qty > 0) want[g.ToString()] = qty;
                }

                return new TradeOfferDto(
                    Id: o.Id,
                    FromPlayerId: o.FromPlayerId,
                    ToPlayerId: o.ToPlayerId,
                    Give: give,
                    Want: want,
                    Status: o.Status.ToString());
            })
            .ToArray();

        LegalActionSummary sum = view.LegalSummary;
        var legal = new LegalActionsDto(
            CanRollDice: sum.CanRollDice,
            CanEndPhase: sum.CanEndPhase,
            CanOpenTrade: sum.CanOpenTrade,
            CanBuildRoad: sum.CanBuildRoad,
            CanBuildBoat: sum.CanBuildBoat,
            CanBuildNha: sum.CanBuildNha,
            CanUpgradeDinh: sum.CanUpgradeDinh,
            CanAttachXuongNghe: sum.CanAttachXuongNghe,
            CanBuildDike: sum.CanBuildDike,
            CanBuyHuongUoc: sum.CanBuyHuongUoc,
            CraftableGoods: sum.CraftableGoods,
            LegalVertexIds: sum.LegalVertexIds,
            LegalRoadEdgeIds: sum.LegalRoadEdgeIds,
            LegalBoatEdgeIds: sum.LegalBoatEdgeIds,
            LegalDikeHexIds: sum.LegalDikeHexIds,
            LegalNuocLonHexIds: sum.LegalNuocLonHexIds,
            LegalUpgradeVertexIds: sum.LegalUpgradeVertexIds,
            LegalXuongNgheVertexIds: sum.LegalXuongNgheVertexIds);

        int[]? lastDice = pub.LastDice.HasValue
            ? [pub.LastDice.Value.Die1, pub.LastDice.Value.Die2]
            : null;

        return new PlayerViewDto(
            ScenarioId: $"live-{context.RoomCode}",
            ScenarioLabel: context.RoomName,
            RoomCode: context.RoomCode,
            Round: pub.Round,
            TurnNumber: pub.TurnNumber,
            Phase: pub.Phase,
            PhaseSecondsRemaining: context.PhaseSecondsRemaining,
            PhaseSecondsTotal: context.PhaseSecondsTotal,
            CurrentPlayerId: pub.CurrentPlayerId,
            MyPlayerId: view.ViewerPlayerId,
            LastDice: lastDice,
            ChoPhienMarketTradesLeft: view.ChoPhienMarketTradesLeft,
            ChoPhienFreeTradeSeconds: context.ChoPhienFreeTradeSeconds,
            BotSpeed: context.BotSpeed,
            Tiles: tiles,
            RiverEdgeIds: pub.RiverEdgeIds,
            Buildings: buildings,
            Edges: edges,
            Players: players,
            MyHand: myHand,
            Bank: bank,
            ActiveHoiLangs: hoiLangs,
            TradeOffers: tradeOffers,
            Logs: context.Logs,
            LegalActions: legal,
            DiscardRequiredCount: view.RequiredDiscardCount,
            PendingDinhUpgradeVertexId: null,
            WinnerId: pub.WinnerId,
            PendingPlayers: pub.PendingPlayers,
            ExpectingSetupRoad: pub.ExpectingSetupRoad,
            VictoryPointsToWin: pub.Config.VictoryPointsToWin,
            ConfigName: pub.Config.ConfigName);
    }
}
