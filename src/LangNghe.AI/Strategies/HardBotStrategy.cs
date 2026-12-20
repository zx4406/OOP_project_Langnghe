using LangNghe.AI.Determinization;
using LangNghe.AI.Personalities;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;

namespace LangNghe.AI.Strategies;

/// <summary>
/// Hard difficulty Bot AI (GDD Section 14.2 &amp; 14.4):
/// Extends NormalBotStrategy with opponent card-counting &amp; threat analysis,
/// urgent Mam crafting before fish spoilage, tactical HuongUoc timing,
/// and bounded 1-2 turn Monte Carlo rollouts using GameStateDeterminizer + GameState.Clone().
/// </summary>
public sealed class HardBotStrategy : NormalBotStrategy
{
    private const int MaxMonteCarloCandidates = 4;
    private const int DeterminizationSamples = 3;
    private const int MaxRolloutPlies = 5;

    private readonly GameStateDeterminizer _determinizer;
    private readonly GameEngine _simulationEngine;
    private readonly ScoringService _scoringService;
    private readonly LegalActionGenerator _legalActionGenerator;
    private readonly Dictionary<Type, Func<ScoreContext, GameAction, IReadOnlyDictionary<string, double>, double>> _hardBonusDispatch;

    public HardBotStrategy(
        BotPersonality personality,
        GameStateDeterminizer? determinizer = null)
        : base(personality)
    {
        _determinizer = determinizer ?? new GameStateDeterminizer();
        _simulationEngine = new GameEngine();
        _scoringService = new ScoringService();
        _legalActionGenerator = new LegalActionGenerator();
        _hardBonusDispatch = new Dictionary<Type, Func<ScoreContext, GameAction, IReadOnlyDictionary<string, double>, double>>
        {
            [typeof(CraftGoodsAction)] = (ctx, a, _) => ScoreHardCraftBonus(ctx, (CraftGoodsAction)a),
            [typeof(MoveNuocLonAction)] = (ctx, a, threats) => ScoreTileAgainstThreatTable(ctx, ((MoveNuocLonAction)a).TargetTileId, threats),
            [typeof(PlayHuongUocAction)] = (ctx, a, threats) => ScoreHardHuongUocTiming(ctx, (PlayHuongUocAction)a, threats),
            [typeof(BuildNhaAction)] = (ctx, _, _) => ctx.Self.ClanId != ClanId.ChaiLuoi && ctx.View.MyHand.CaSpoiling > 0 ? 26.0 : 14.0,
            [typeof(UpgradeDinhAction)] = (_, _, _) => 14.0,
            [typeof(EndPhaseAction)] = (ctx, _, _) =>
                ctx.Pub.Phase == TurnPhase.BuildAndAction && ctx.Self.ClanId != ClanId.ChaiLuoi && ctx.View.MyHand.CaSpoiling > 0
                    ? -22.0 * ctx.View.MyHand.CaSpoiling
                    : 0.0
        };
    }

    public override string DifficultyKey => "Hard";

    // Hard bot refuses trades that help any opponent close to winning (>= 7 VP)
    protected override int LeaderTradeDeclineVp => 7;
    protected override int LeaderNuocLonThresholdVp => 5;

    public override GameAction ChooseAction(PlayerView view, IRng rng)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(rng);

        IReadOnlyList<GameAction> legal = view.LegalActions;
        if (legal.Count == 0)
        {
            throw new InvalidMoveException(ErrorCode.InvalidAction,
                $"HardBot ({view.ViewerPlayerId}) has no legal actions in phase {view.PublicState.Phase}.");
        }

        if (view.PublicState.Phase == TurnPhase.NuocLonDiscard && view.RequiredDiscardCount > 0)
        {
            return BuildSmartDiscardAction(view, Personality);
        }

        if (view.PublicState.Phase == TurnPhase.Trade &&
            view.PublicState.CurrentPlayerId == view.ViewerPlayerId &&
            TryBuildTradeProposal(view, out ProposeTradeAction? proposal))
        {
            return proposal!;
        }

        if (legal.Count == 1)
        {
            return legal[0];
        }

        ScoreContext ctx = BuildScoreContext(view);
        Dictionary<string, double> threatByOpponent = EstimateOpponentThreats(ctx);

        // Rank all legal moves with enhanced tactical heuristic
        var scored = new List<(GameAction Action, double HeuristicScore)>(legal.Count);
        foreach (GameAction action in legal)
        {
            double hScore = ScoreAction(ctx, action) + ComputeHardTacticalBonus(ctx, action, threatByOpponent);
            scored.Add((action, hScore));
        }

        scored.Sort((a, b) => b.HeuristicScore.CompareTo(a.HeuristicScore));

        // Run bounded Monte Carlo determinization rollouts for top competitive decisions
        bool shouldRollout = view.PublicState.Phase is TurnPhase.BuildAndAction or TurnPhase.Setup or TurnPhase.NuocLonMove or TurnPhase.Trade
                             && scored.Count >= 2;

        if (!shouldRollout)
        {
            return scored[0].Action;
        }

        int candidateCount = Math.Min(MaxMonteCarloCandidates, scored.Count);
        IReadOnlyList<GameState> samples = _determinizer.CreateRolloutSamples(view, rng, DeterminizationSamples);

        GameAction bestAction = scored[0].Action;
        double bestCombined = double.NegativeInfinity;

        for (int i = 0; i < candidateCount; i++)
        {
            (GameAction candidate, double hScore) = scored[i];
            double rolloutAvg = EvaluateCandidateWithRollouts(candidate, view.ViewerPlayerId, samples, rng);
            double combined = hScore * 0.55 + rolloutAvg * 0.45 + rng.Next(1000) * 1e-6;
            if (combined > bestCombined)
            {
                bestCombined = combined;
                bestAction = candidate;
            }
        }

        return bestAction;
    }

    /// <summary>
    /// Estimates each opponent's build readiness &amp; victory threat using public card counts and production.
    /// </summary>
    private static Dictionary<string, double> EstimateOpponentThreats(ScoreContext ctx)
    {
        var threats = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (PublicPlayerView opp in ctx.Pub.Players)
        {
            if (opp.Id == ctx.Self.Id || opp.Presence == PlayerPresence.Abandoned) continue;

            double vpThreat = opp.PublicVp * 6.0 + (opp.PublicVp >= 7 ? 24.0 : 0.0);
            // Card-counting: opponents holding >= 4 raw cards or >= 2 luxury goods are primed for Nha/Dinh
            double handThreat = opp.TotalRawCards * 1.8 + opp.TotalGoodsCards * 4.0 + opp.TotalHuongUocCards * 2.5;
            if (opp.TotalRawCards >= 5) handThreat += 8.0;

            threats[opp.Id] = vpThreat + handThreat;
        }

        return threats;
    }

    private double ComputeHardTacticalBonus(
        ScoreContext ctx,
        GameAction action,
        IReadOnlyDictionary<string, double> opponentThreats)
    {
        return _hardBonusDispatch.TryGetValue(action.GetType(), out var bonusFn)
            ? bonusFn(ctx, action, opponentThreats)
            : 0.0;
    }

    private static double ScoreHardCraftBonus(ScoreContext ctx, CraftGoodsAction craft)
    {
        // Urgent Mam crafting before spoiling Ca is lost at EndPhase!
        if (craft.GoodsType == GoodsType.Mam && ctx.Self.ClanId != ClanId.ChaiLuoi)
        {
            if (ctx.View.MyHand.CaSpoiling >= 2) return 70.0;
            if (ctx.View.MyHand.CaSpoiling == 1 && ctx.View.MyHand.CaFresh >= 1) return 55.0;
        }

        return 6.0;
    }

    private double ScoreHardHuongUocTiming(
        ScoreContext ctx,
        PlayHuongUocAction action,
        IReadOnlyDictionary<string, double> opponentThreats)
    {
        HuongUocHandCardView? card = ctx.View.MyHand.HuongUocCards.FirstOrDefault(c => c.InstanceId == action.CardInstanceId);
        if (card is null) return 0.0;

        return card.Type switch
        {
            // Play TuanPhu immediately to clear NuocLon off our own high-pip tile or strike highest-threat leader
            HuongUocType.TuanPhu =>
                (IsNuocLonOnOwnProductiveTile(ctx) ? 45.0 : 0.0) +
                (action.TargetTileId is not null ? ScoreTileAgainstThreatTable(ctx, action.TargetTileId, opponentThreats) : 0.0),

            // Play ThuMua targeting the resource opponents' highest-pip tiles produce most
            HuongUocType.ThuMua when action.ChosenResources is { Count: > 0 } =>
                EstimateOpponentResourceSupply(ctx, action.ChosenResources[0], opponentThreats) * 4.0,

            // Play MuaVang when yield >= 2 cards
            HuongUocType.MuaVang when action.ChosenNumber.HasValue =>
                EstimateYieldForNumber(ctx, action.ChosenNumber.Value) >= 2 ? 32.0 : -15.0,

            // Play DongKhoi when it immediately closes our next build deficit
            HuongUocType.DongKhoi when action.ChosenResources is { Count: > 0 } =>
                action.ChosenResources.Count(r => ctx.MyNeeds.GetValueOrDefault(r, 0) > 0) * 16.0,

            _ => 8.0
        };
    }

    private static bool IsNuocLonOnOwnProductiveTile(ScoreContext ctx)
    {
        PublicTileView? flooded = ctx.Pub.Tiles.FirstOrDefault(t => t.HasNuocLon);
        if (flooded is null || !flooded.NumberToken.HasValue) return false;
        if (!Topology.TileVertices.TryGetValue(flooded.TileId, out IReadOnlyList<string>? verts)) return false;

        return ctx.Pub.Buildings.Any(b => b.OwnerId == ctx.Self.Id && verts.Contains(b.VertexId));
    }

    private static double ScoreTileAgainstThreatTable(
        ScoreContext ctx,
        string tileId,
        IReadOnlyDictionary<string, double> opponentThreats)
    {
        if (!ctx.TilesById.TryGetValue(tileId, out PublicTileView? tile) || !tile.NumberToken.HasValue)
        {
            return 0.0;
        }

        int pips = ctx.Pub.Config.GetDicePips(tile.NumberToken.Value);
        if (!Topology.TileVertices.TryGetValue(tileId, out IReadOnlyList<string>? verts))
        {
            return 0.0;
        }

        double delta = 0.0;
        foreach (PublicBuildingView b in ctx.Pub.Buildings)
        {
            if (!verts.Contains(b.VertexId)) continue;
            int mult = b.BuildingKind == "Dinh" ? 2 : 1;
            if (b.OwnerId == ctx.Self.Id)
            {
                delta -= pips * mult * 8.0;
            }
            else if (opponentThreats.TryGetValue(b.OwnerId, out double threat))
            {
                delta += (threat / 20.0) * pips * mult * 3.5;
            }
        }

        return delta;
    }

    private static double EstimateOpponentResourceSupply(
        ScoreContext ctx,
        ResourceType resource,
        IReadOnlyDictionary<string, double> opponentThreats)
    {
        double supplyScore = 0.0;
        foreach (PublicTileView tile in ctx.Pub.Tiles)
        {
            if (tile.HasNuocLon || tile.TileType.ToResourceType() != resource || !tile.NumberToken.HasValue)
                continue;

            int pips = ctx.Pub.Config.GetDicePips(tile.NumberToken.Value);
            if (!Topology.TileVertices.TryGetValue(tile.TileId, out IReadOnlyList<string>? verts))
                continue;

            foreach (PublicBuildingView b in ctx.Pub.Buildings)
            {
                if (b.OwnerId == ctx.Self.Id || !verts.Contains(b.VertexId)) continue;
                int yield = b.BuildingKind == "Dinh" ? 2 : 1;
                double threatFactor = opponentThreats.GetValueOrDefault(b.OwnerId, 10.0) / 15.0;
                supplyScore += pips * yield * threatFactor;
            }
        }

        return supplyScore;
    }

    private double EvaluateCandidateWithRollouts(
        GameAction candidate,
        string selfId,
        IReadOnlyList<GameState> samples,
        IRng rng)
    {
        double totalEval = 0.0;
        int validSamples = 0;

        foreach (GameState sample in samples)
        {
            GameState sim = sample.Clone();
            ActionResult firstRes = _simulationEngine.TryApply(sim, candidate);
            if (!firstRes.Succeeded)
            {
                continue;
            }

            // Simulate bounded 1-2 turn horizon using fast greedy rollout policy
            for (int ply = 0; ply < MaxRolloutPlies && sim.TurnState.Phase != TurnPhase.Finished; ply++)
            {
                bool isConcurrentPhase = sim.TurnState.Phase is
                    TurnPhase.RollFirstPlayer or TurnPhase.NuocLonDiscard or TurnPhase.ChoPhienFreeTrade;
                string actorId = isConcurrentPhase && sim.TurnState.PendingPlayers.Count > 0
                    ? sim.TurnState.PendingPlayers.First()
                    : sim.GetCurrentPlayer().Id;

                IReadOnlyList<GameAction> nextLegal = _legalActionGenerator.Generate(sim, actorId);
                if (nextLegal.Count == 0)
                {
                    break;
                }

                GameAction fastMove = PickFastRolloutMove(nextLegal, rng);
                ActionResult stepRes = _simulationEngine.TryApply(sim, fastMove);
                if (!stepRes.Succeeded)
                {
                    break;
                }
            }

            totalEval += EvaluateSimulatedState(sim, selfId);
            validSamples++;
        }

        return validSamples > 0 ? totalEval / validSamples : 0.0;
    }

    private static GameAction PickFastRolloutMove(IReadOnlyList<GameAction> legal, IRng rng)
    {
        if (legal.Count == 1) return legal[0];

        // Prioritize VP-advancing actions cleanly during fast rollout without heavy recursion
        GameAction? vpAction = legal.FirstOrDefault(a =>
            a.GetType() == typeof(UpgradeDinhAction) ||
            a.GetType() == typeof(BuildNhaAction));
        if (vpAction is not null) return vpAction;

        GameAction? prodAction = legal.FirstOrDefault(a =>
            a.GetType() == typeof(CraftGoodsAction) ||
            a.GetType() == typeof(AttachXuongNgheAction) ||
            a.GetType() == typeof(RollDiceAction) ||
            a.GetType() == typeof(RollFirstPlayerAction));
        if (prodAction is not null) return prodAction;

        GameAction? endAction = legal.FirstOrDefault(a =>
            a.GetType() == typeof(EndPhaseAction) ||
            a.GetType() == typeof(EndChoPhienFreeTradeAction));
        if (endAction is not null && rng.Next(100) < 65) return endAction;

        return legal[rng.Next(legal.Count)];
    }

    private double EvaluateSimulatedState(GameState state, string selfId)
    {
        Player self = state.GetPlayer(selfId);
        VpBreakdown myVp = _scoringService.CalculateVp(state, self);

        if (state.WinnerId == selfId)
        {
            return 1000.0;
        }

        if (state.WinnerId is not null)
        {
            return -500.0;
        }

        double maxOppVp = 0.0;
        foreach (Player p in state.Players)
        {
            if (p.Id == selfId || p.IsAbandoned) continue;
            double oppVp = _scoringService.CalculateVp(state, p).PublicVp;
            if (oppVp > maxOppVp) maxOppVp = oppVp;
        }

        // Production power across all owned buildings (weighted by dice pips & Dinh = 2x)
        double productionPower = 0.0;
        var coveredRes = new HashSet<ResourceType>();
        foreach (Building b in state.Board.GetBuildingsOwnedBy(selfId))
        {
            if (!Topology.Vertices.TryGetValue(b.VertexId, out VertexTopology? v)) continue;
            int yield = b.GetProductionYield();
            foreach (string tileId in v.AdjacentTileIds)
            {
                if (!state.Board.Tiles.TryGetValue(tileId, out Tile? t)) continue;
                if (t.NumberToken.HasValue && state.Board.NuocLonTileId != tileId)
                {
                    productionPower += state.Config.GetDicePips(t.NumberToken.Value) * yield;
                }

                if (t.ProducedResource.HasValue)
                {
                    coveredRes.Add(t.ProducedResource.Value);
                }
            }
        }

        int workshops = state.Board.GetBuildingsOwnedBy(selfId).Count(b => b.HasXuongNghe);
        int handRaw = self.Hand.CountRaw();
        int handGoods = self.Hand.CountGoods();
        int spoilingPenalty = self.Clan.IsFishImmuneToSpoilage() ? 0 : self.Hand.CaSpoiling * 10;

        // Avoid sitting above NuocLon discard limit unnecessarily
        int limit = state.Board.PlayerHasDinhBenefit(selfId, DinhBenefit.KhoThoc)
            ? state.Config.KhoThocHandDiscardLimit
            : state.Config.DefaultHandDiscardLimit;
        double overLimitPenalty = handRaw + handGoods > limit ? (handRaw + handGoods - limit) * 6.0 : 0.0;

        return myVp.TotalVp * 42.0
               - maxOppVp * 18.0
               + productionPower * 2.2
               + coveredRes.Count * 7.0
               + workshops * 12.0 * Personality.XuongNgheWeight
               + Math.Min(handRaw, 7) * 3.0
               + handGoods * 9.0 * Personality.LuxuryHoldWeight
               + self.Hand.HuongUocCards.Count * 6.0
               - spoilingPenalty
               - overLimitPenalty;
    }
}
