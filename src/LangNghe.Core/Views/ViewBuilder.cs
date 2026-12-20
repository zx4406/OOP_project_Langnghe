using LangNghe.Core.Algorithms;
using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine;
using LangNghe.Core.Engine.Handlers;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Views;

/// <summary>
/// Projects authoritative GameState into a hidden-information-safe PlayerView for a single viewer.
/// </summary>
public sealed class ViewBuilder
{
    private readonly ScoringService _scoringService;
    private readonly LegalActionGenerator _legalActionGenerator;
    private readonly LongestChainCalculator _chainCalculator;

    public ViewBuilder()
        : this(new ScoringService(), new LegalActionGenerator(), new LongestChainCalculator())
    {
    }

    public ViewBuilder(
        ScoringService scoringService,
        LegalActionGenerator legalActionGenerator,
        LongestChainCalculator chainCalculator)
    {
        _scoringService = scoringService ?? throw new ArgumentNullException(nameof(scoringService));
        _legalActionGenerator = legalActionGenerator ?? throw new ArgumentNullException(nameof(legalActionGenerator));
        _chainCalculator = chainCalculator ?? throw new ArgumentNullException(nameof(chainCalculator));
    }

    public PublicGameState BuildPublicState(GameState state, string? viewerPlayerId = null)
    {
        ArgumentNullException.ThrowIfNull(state);

        bool isFinished = state.TurnState.Phase == TurnPhase.Finished;

        var tiles = state.Board.Topology.TileSlots
            .Select(slot =>
            {
                Tile t = state.Board.Tiles[slot.TileId];
                return new PublicTileView(
                    t.TileId,
                    t.Coord.Q,
                    t.Coord.R,
                    t.TileType,
                    t.NumberToken,
                    HasNuocLon: state.Board.NuocLonTileId == t.TileId,
                    HasDike: state.Board.HasDike(t.TileId),
                    DikeOwnerId: state.Board.GetDikeOwner(t.TileId));
            })
            .ToArray();

        var buildings = state.Board.Buildings.Values
            .OrderBy(b => b.VertexId, StringComparer.Ordinal)
            .Select(b => new PublicBuildingView(
                b.VertexId,
                b.OwnerId,
                b.BuildingKind,
                b.Benefit,
                b.HasXuongNghe,
                b.XuongNgheUsedThisTurn))
            .ToArray();

        var pathPieces = state.Board.PathPieces.Values
            .OrderBy(p => p.EdgeId, StringComparer.Ordinal)
            .Select(p => new PublicPathPieceView(p.EdgeId, p.OwnerId, p.PieceKind))
            .ToArray();

        var bank = new PublicBankView(
            new Dictionary<ResourceType, int>(state.Bank.RawSupply),
            new Dictionary<GoodsType, int>(state.Bank.GoodsSupply),
            state.HuongUocDeck.Count);

        var players = state.Players
            .Select(p =>
            {
                VpBreakdown vp = _scoringService.CalculateVp(state, p);
                bool showFullBreakdown = isFinished || p.Id == viewerPlayerId;
                return new PublicPlayerView(
                    Id: p.Id,
                    Name: p.Name,
                    Color: p.Color,
                    ClanId: p.Clan.Id,
                    IsBot: p.IsBot,
                    Presence: p.Presence,
                    MissedTurns: p.MissedTurns,
                    PublicVp: isFinished ? vp.TotalVp : vp.PublicVp,
                    TotalRawCards: p.Hand.CountRaw(),
                    TotalGoodsCards: p.Hand.CountGoods(),
                    TotalHuongUocCards: p.Hand.HuongUocCards.Count,
                    TuanPhuPlayed: p.TuanPhuPlayed,
                    TotalMamCrafted: p.TotalMamCrafted,
                    TotalDikesBuilt: p.TotalDikesBuilt,
                    MaxSingleRollProduction: p.MaxSingleRollProduction,
                    LongestChain: _chainCalculator.CalculateForPlayer(state.Board, p.Id),
                    DinhBenefits: state.Board.GetPlayerDinhBenefits(p.Id),
                    Stock: new Dictionary<PieceStockType, int>(p.Stock),
                    ChoPhienMarketTradesUsed: p.ChoPhienMarketTradesUsed,
                    RevealedVpBreakdown: showFullBreakdown ? vp : null);
            })
            .ToArray();

        var activeHoiLangs = state.ActiveHoiLangs
            .Select(slot => new PublicHoiLangView(
                slot.Card.Type,
                slot.Card.StealAllowed,
                slot.HolderPlayerId,
                slot.HolderMetric,
                state.Players.ToDictionary(p => p.Id, p => slot.Card.FormatProgress(state, p), StringComparer.Ordinal)))
            .ToArray();

        var tradeOffers = state.TradeOffers
            .Where(o => o.Status == TradeOfferStatus.Pending)
            .Select(o => new PublicTradeOfferView(
                o.Id,
                o.FromPlayerId,
                o.ToPlayerId,
                o.GiveRaw,
                o.GiveGoods,
                o.WantRaw,
                o.WantGoods,
                o.Status,
                o.DeclinedByPlayerIds.ToArray()))
            .ToArray();

        return new PublicGameState(
            GameId: state.GameId,
            Config: state.Config,
            Round: state.TurnState.Round,
            TurnNumber: state.TurnState.TurnNumber,
            Phase: state.TurnState.Phase,
            CurrentPlayerId: state.GetCurrentPlayer().Id,
            PendingPlayers: state.TurnState.PendingPlayers.ToArray(),
            SetupStepIndex: state.TurnState.SetupStepIndex,
            ExpectingSetupRoad: state.TurnState.ExpectingSetupRoad,
            PendingSetupAnchorVertexId: state.TurnState.PendingSetupAnchorVertexId,
            LastDice: state.TurnState.LastDice,
            WinnerId: state.WinnerId,
            RoundsCompletedSinceChoPhien: state.TurnState.RoundsCompletedSinceChoPhien,
            TurnsCompletedInCurrentRound: state.TurnState.TurnsCompletedInCurrentRound,
            Tiles: tiles,
            RiverEdgeIds: state.Board.RiverEdgeIds.ToArray(),
            Buildings: buildings,
            PathPieces: pathPieces,
            Bank: bank,
            Players: players,
            ActiveHoiLangs: activeHoiLangs,
            TradeOffers: tradeOffers);
    }

    public PlayerView BuildForPlayer(GameState state, string viewerPlayerId)
    {
        ArgumentNullException.ThrowIfNull(state);
        Player viewer = state.GetPlayer(viewerPlayerId);

        PublicGameState publicState = BuildPublicState(state, viewerPlayerId);
        VpBreakdown myVp = _scoringService.CalculateVp(state, viewer);

        var handCards = viewer.Hand.HuongUocCards
            .Select(e => new HuongUocHandCardView(
                e.InstanceId,
                e.Card.Type,
                e.Card.CardKey,
                DrawnThisTurn: e.DrawnOnTurnNumber == state.TurnState.TurnNumber,
                IsHiddenVp: e.Card.IsHiddenVpCard,
                IsRevealed: e.IsRevealed))
            .ToArray();

        var myHand = new PrivateHandView(
            Raw: viewer.Hand.GetRawSnapshot(),
            CaFresh: viewer.Hand.CaFresh,
            CaSpoiling: viewer.Hand.CaSpoiling,
            Goods: new Dictionary<GoodsType, int>(viewer.Hand.Goods),
            HuongUocCards: handCards,
            FullVpBreakdown: myVp);

        IReadOnlyList<GameAction> legalActions = _legalActionGenerator.Generate(state, viewerPlayerId);
        LegalActionSummary legalSummary = _legalActionGenerator.BuildSummary(state, viewerPlayerId);

        int requiredDiscard = 0;
        if (state.TurnState.Phase == TurnPhase.NuocLonDiscard && state.TurnState.PendingPlayers.Contains(viewerPlayerId))
        {
            int limit = DiceRollHandler.GetHandDiscardLimit(state, viewer);
            requiredDiscard = NuocLonHandler.ComputeRequiredDiscardCount(viewer, limit);
        }

        int choPhienTradesLeft = 0;
        if (state.TurnState.Phase == TurnPhase.ChoPhienMarket && state.GetCurrentPlayer().Id == viewerPlayerId)
        {
            choPhienTradesLeft = Math.Max(0, ChoPhienHandler.GetMaxMarketTrades(state, viewer) - viewer.ChoPhienMarketTradesUsed);
        }

        return new PlayerView(
            ViewerPlayerId: viewerPlayerId,
            PublicState: publicState,
            MyHand: myHand,
            LegalActions: legalActions,
            LegalSummary: legalSummary,
            RequiredDiscardCount: requiredDiscard,
            ChoPhienMarketTradesLeft: choPhienTradesLeft,
            HuongUocPlayedThisTurn: viewer.HuongUocPlayedThisTurn);
    }
}
