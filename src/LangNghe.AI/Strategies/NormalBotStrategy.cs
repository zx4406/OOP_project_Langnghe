using LangNghe.AI.Personalities;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;

namespace LangNghe.AI.Strategies;

/// <summary>
/// Normal difficulty Bot AI (GDD Section 14.2 &amp; 14.3):
/// Scores legal actions using dice probabilities (5/36..1/36), resource diversity,
/// personality-driven HoiLang targets, moving NuocLon onto the leader's best hex,
/// and GDD 14.2 trade rules (accept if helps next build &amp; proposer &lt;= 7 VP; decline &gt;= 8 VP; max 2 offers/turn).
/// </summary>
public class NormalBotStrategy : BotStrategyBase
{
    private const int MaxTradeProposalsPerTurn = 2;

    private readonly Dictionary<Type, Func<ScoreContext, GameAction, double>> _scorers;
    private readonly Dictionary<string, (int TurnNumber, int ProposalsMade)> _proposalTracker = new(StringComparer.Ordinal);

    public NormalBotStrategy(BotPersonality personality)
        : base(personality)
    {
        _scorers = new Dictionary<Type, Func<ScoreContext, GameAction, double>>
        {
            [typeof(RollFirstPlayerAction)] = (_, _) => 100.0,
            [typeof(RollDiceAction)] = (_, _) => 50.0,
            [typeof(SetupPlaceNhaAction)] = (ctx, a) => ScoreSetupNha(ctx, (SetupPlaceNhaAction)a),
            [typeof(SetupPlaceRoadAction)] = (ctx, a) => ScoreSetupRoad(ctx, (SetupPlaceRoadAction)a),
            [typeof(MoveNuocLonAction)] = (ctx, a) => ScoreMoveNuocLon(ctx, (MoveNuocLonAction)a),
            [typeof(BuildNhaAction)] = (ctx, a) => ScoreBuildNha(ctx, (BuildNhaAction)a),
            [typeof(UpgradeDinhAction)] = (ctx, a) => ScoreUpgradeDinh(ctx, (UpgradeDinhAction)a),
            [typeof(AttachXuongNgheAction)] = (ctx, a) => ScoreAttachXuongNghe(ctx, (AttachXuongNgheAction)a),
            [typeof(CraftGoodsAction)] = (ctx, a) => ScoreCraftGoods(ctx, (CraftGoodsAction)a),
            [typeof(BuildRoadAction)] = (ctx, a) => ScoreBuildRoad(ctx, (BuildRoadAction)a),
            [typeof(BuildBoatAction)] = (ctx, a) => ScoreBuildBoat(ctx, (BuildBoatAction)a),
            [typeof(BuildDikeAction)] = (ctx, a) => ScoreBuildDike(ctx, (BuildDikeAction)a),
            [typeof(BuyHuongUocAction)] = (ctx, a) => ScoreBuyHuongUoc(ctx, (BuyHuongUocAction)a),
            [typeof(PlayHuongUocAction)] = (ctx, a) => ScorePlayHuongUoc(ctx, (PlayHuongUocAction)a),
            [typeof(BankTradeAction)] = (ctx, a) => ScoreBankTrade(ctx, (BankTradeAction)a),
            [typeof(LuxuryTradeAction)] = (ctx, a) => ScoreLuxuryTrade(ctx, (LuxuryTradeAction)a),
            [typeof(ChoPhienMarketTradeAction)] = (ctx, a) => ScoreChoPhienMarketTrade(ctx, (ChoPhienMarketTradeAction)a),
            [typeof(RespondTradeAction)] = (ctx, a) => ScoreRespondTrade(ctx, (RespondTradeAction)a),
            [typeof(EndChoPhienFreeTradeAction)] = (_, _) => 10.0,
            [typeof(EndPhaseAction)] = (ctx, _) => ScoreEndPhase(ctx),
            [typeof(DiscardCardsAction)] = (_, _) => 50.0
        };
    }

    public override string DifficultyKey => "Normal";

    protected virtual int LeaderTradeDeclineVp => 8;
    protected virtual int LeaderNuocLonThresholdVp => 6;

    public override GameAction ChooseAction(PlayerView view, IRng rng)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(rng);

        IReadOnlyList<GameAction> legal = view.LegalActions;
        if (legal.Count == 0)
        {
            throw new InvalidMoveException(ErrorCode.InvalidAction,
                $"{DifficultyKey}Bot ({view.ViewerPlayerId}) has no legal actions in phase {view.PublicState.Phase}.");
        }

        // Smart discard selection when over hand limit on 7
        if (view.PublicState.Phase == TurnPhase.NuocLonDiscard && view.RequiredDiscardCount > 0)
        {
            return BuildSmartDiscardAction(view, Personality);
        }

        // Optional P2P trade proposal during active Trade phase (strictly capped at 2 offers/turn per GDD 14.2)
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
        GameAction bestAction = legal[0];
        double bestScore = double.NegativeInfinity;

        foreach (GameAction action in legal)
        {
            double score = ScoreAction(ctx, action) + rng.Next(1000) * 1e-6;
            if (score > bestScore)
            {
                bestScore = score;
                bestAction = action;
            }
        }

        return bestAction;
    }

    protected ScoreContext BuildScoreContext(PlayerView view)
    {
        PublicGameState pub = view.PublicState;
        PublicPlayerView self = GetSelf(view);
        Dictionary<string, PublicTileView> tilesById = IndexTiles(pub);
        HashSet<ResourceType> myResources = GetPlayerCoveredResources(self.Id, pub, tilesById);
        Dictionary<ResourceType, int> myNeeds = ComputePriorityBuildNeeds(view, Personality);
        var activeHoiLangTypes = new HashSet<HoiLangType>(pub.ActiveHoiLangs.Select(h => h.Type));

        return new ScoreContext(view, pub, self, tilesById, myResources, myNeeds, activeHoiLangTypes);
    }

    protected double ScoreAction(ScoreContext ctx, GameAction action)
    {
        if (_scorers.TryGetValue(action.GetType(), out Func<ScoreContext, GameAction, double>? scorer))
        {
            return scorer(ctx, action);
        }

        return 0.0;
    }

    protected bool TryBuildTradeProposal(PlayerView view, out ProposeTradeAction? proposal)
    {
        proposal = null;
        PublicGameState pub = view.PublicState;

        // Do not stack another offer while one of ours is still pending
        if (pub.TradeOffers.Any(o => o.FromPlayerId == view.ViewerPlayerId && o.Status == TradeOfferStatus.Pending))
        {
            return false;
        }

        string trackerKey = $"{pub.GameId}:{view.ViewerPlayerId}";
        if (_proposalTracker.TryGetValue(trackerKey, out var tracked) && tracked.TurnNumber == pub.TurnNumber)
        {
            if (tracked.ProposalsMade >= MaxTradeProposalsPerTurn)
            {
                return false;
            }
        }
        else
        {
            tracked = (pub.TurnNumber, 0);
        }

        // Only propose if personality is willing and we have a clear need + clear surplus
        Dictionary<ResourceType, int> needs = ComputePriorityBuildNeeds(view, Personality);
        ResourceType? wanted = null;
        int maxNeed = 0;
        foreach ((ResourceType res, int qty) in needs)
        {
            if (qty > maxNeed)
            {
                maxNeed = qty;
                wanted = res;
            }
        }

        if (!wanted.HasValue)
        {
            return false;
        }

        ResourceType? surplus = null;
        int bestSurplus = 0;
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            if (res == wanted.Value || needs.GetValueOrDefault(res, 0) > 0) continue;
            int have = view.MyHand.Raw.GetValueOrDefault(res, 0);
            int minKeep = 2;
            if (have >= minKeep && have > bestSurplus)
            {
                bestSurplus = have;
                surplus = res;
            }
        }

        if (!surplus.HasValue)
        {
            return false;
        }

        // Choose an active opponent below the leader threshold who holds at least 1 raw card
        PublicPlayerView self = GetSelf(view);
        PublicPlayerView? target = pub.Players
            .Where(p => p.Id != view.ViewerPlayerId &&
                        p.Presence is PlayerPresence.Active or PlayerPresence.BotTakeover &&
                        p.PublicVp < LeaderTradeDeclineVp &&
                        p.PublicVp <= self.PublicVp + 1 &&
                        p.TotalRawCards > 0)
            .OrderBy(p => p.PublicVp)
            .ThenByDescending(p => p.TotalRawCards)
            .FirstOrDefault();

        if (target is null)
        {
            return false;
        }

        _proposalTracker[trackerKey] = (pub.TurnNumber, tracked.ProposalsMade + 1);
        proposal = new ProposeTradeAction(
            view.ViewerPlayerId,
            target.Id,
            GiveRaw: new Dictionary<ResourceType, int> { [surplus.Value] = 1 },
            GiveGoods: new Dictionary<GoodsType, int>(),
            WantRaw: new Dictionary<ResourceType, int> { [wanted.Value] = 1 },
            WantGoods: new Dictionary<GoodsType, int>());
        return true;
    }

    protected virtual double ScoreSetupNha(ScoreContext ctx, SetupPlaceNhaAction action) =>
        ScoreVertexProduction(action.VertexId, ctx.Pub, ctx.TilesById, ctx.MyResources, Personality);

    protected virtual double ScoreSetupRoad(ScoreContext ctx, SetupPlaceRoadAction action) =>
        ScoreEdgeExpansion(action.EdgeId, ctx.Pub, ctx.Self.Id, ctx.TilesById, ctx.MyResources, Personality);

    protected virtual double ScoreMoveNuocLon(ScoreContext ctx, MoveNuocLonAction action) =>
        ScoreNuocLonTarget(action.TargetTileId, ctx.Pub, ctx.Self.Id, ctx.TilesById, ctx.MyNeeds, LeaderNuocLonThresholdVp);

    protected virtual double ScoreBuildNha(ScoreContext ctx, BuildNhaAction action)
    {
        double spotValue = ScoreVertexProduction(action.VertexId, ctx.Pub, ctx.TilesById, ctx.MyResources, Personality);
        double luxuryPenalty = ComputeLuxurySpendPenalty(ctx, action.LuxuryPayment);
        double score = (95.0 + spotValue * 1.4) * Personality.NhaWeight - luxuryPenalty;

        // Instant win boost
        if (ctx.View.MyHand.FullVpBreakdown.TotalVp + 1 >= ctx.Pub.Config.VictoryPointsToWin)
        {
            score += 500.0;
        }

        return score;
    }

    protected virtual double ScoreUpgradeDinh(ScoreContext ctx, UpgradeDinhAction action)
    {
        double vertexProd = ScoreVertexProduction(action.VertexId, ctx.Pub, ctx.TilesById, ctx.MyResources, Personality);
        double benefitBonus = ScoreDinhBenefit(ctx, action.Benefit);
        double hoiLangBonus = ctx.ActiveHoiLangs.Contains(HoiLangType.DinhBaGian) ? 28.0 * Personality.HoiLangWeight : 0.0;
        double luxuryPenalty = ComputeLuxurySpendPenalty(ctx, action.LuxuryPayment);

        double score = (105.0 + vertexProd * 1.1 + benefitBonus + hoiLangBonus) * Personality.DinhWeight - luxuryPenalty;
        if (ctx.View.MyHand.FullVpBreakdown.TotalVp + 1 >= ctx.Pub.Config.VictoryPointsToWin)
        {
            score += 500.0;
        }

        return score;
    }

    private double ScoreDinhBenefit(ScoreContext ctx, DinhBenefit benefit)
    {
        bool alreadyHas = ctx.Self.DinhBenefits.Contains(benefit);
        if (alreadyHas) return -15.0;

        return benefit switch
        {
            DinhBenefit.ChoLang => ctx.Self.ClanId == ClanId.ThuongLai ? -10.0 : 18.0 * Personality.MarketTradeWeight,
            DinhBenefit.KhoThoc => 16.0,
            DinhBenefit.BenThuyen => 12.0 * Personality.BoatWeight,
            _ => 0.0
        };
    }

    protected virtual double ScoreAttachXuongNghe(ScoreContext ctx, AttachXuongNgheAction action)
    {
        int ownedWorkshops = ctx.Pub.Buildings.Count(b => b.OwnerId == ctx.Self.Id && b.HasXuongNghe);
        double diminishing = ownedWorkshops == 0 ? 1.25 : ownedWorkshops == 1 ? 0.95 : 0.70;
        double hoiLangBonus = ctx.ActiveHoiLangs.Contains(HoiLangType.XuongLang) ? 26.0 * Personality.HoiLangWeight : 0.0;
        double luxuryPenalty = ComputeLuxurySpendPenalty(ctx, action.LuxuryPayment);

        // Prefer attaching on a Dinh (more permanent core tile)
        bool isDinh = ctx.Pub.Buildings.Any(b => b.VertexId == action.VertexId && b.BuildingKind == "Dinh");
        return (62.0 * diminishing + (isDinh ? 4.0 : 0.0) + hoiLangBonus) * Personality.XuongNgheWeight - luxuryPenalty;
    }

    protected virtual double ScoreCraftGoods(ScoreContext ctx, CraftGoodsAction action)
    {
        double baseScore = 52.0 * Personality.CraftWeight * Personality.GoodsBias.GetValueOrDefault(action.GoodsType, 1.0);

        // TamTang silk crafting refund bonus
        if (ctx.Self.ClanId == ClanId.TamTang && action.GoodsType == GoodsType.LuaSilk)
        {
            baseScore += 18.0;
        }

        // Prevent fish spoilage by turning Ca into Mam (or leverage ChaiLuoi's safe fish bank for Mam engine)
        if (action.GoodsType == GoodsType.Mam && ctx.Self.ClanId != ClanId.ChaiLuoi && ctx.View.MyHand.CaSpoiling > 0)
        {
            baseScore += 32.0 + ctx.View.MyHand.CaSpoiling * 10.0;
        }
        else if (action.GoodsType == GoodsType.Mam && ctx.Self.ClanId == ClanId.ChaiLuoi)
        {
            baseScore += 22.0;
        }

        // HoiLang synergies: LangMam & DaiPhu
        if (action.GoodsType == GoodsType.Mam && ctx.ActiveHoiLangs.Contains(HoiLangType.LangMam))
        {
            baseScore += 22.0 * Personality.HoiLangWeight;
        }

        if (ctx.ActiveHoiLangs.Contains(HoiLangType.DaiPhu) &&
            ctx.View.MyHand.Goods.GetValueOrDefault(action.GoodsType, 0) == 0)
        {
            baseScore += 26.0 * Personality.HoiLangWeight;
        }

        // VP threshold bonus (every 3 goods = +1 VP up to 6 goods)
        int currentGoods = ctx.Self.TotalGoodsCards;
        if (currentGoods < ctx.Pub.Config.MaxGoodsVictoryPoints * ctx.Pub.Config.GoodsPerVictoryPoint &&
            (currentGoods + 1) % ctx.Pub.Config.GoodsPerVictoryPoint == 0)
        {
            baseScore += 45.0 * Personality.LuxuryHoldWeight;
        }

        return baseScore;
    }

    protected virtual double ScoreBuildRoad(ScoreContext ctx, BuildRoadAction action)
    {
        double expansion = ScoreEdgeExpansion(action.EdgeId, ctx.Pub, ctx.Self.Id, ctx.TilesById, ctx.MyResources, Personality);
        double chainBonus = ctx.ActiveHoiLangs.Contains(HoiLangType.DuongLangDaiNhat) ? 18.0 * Personality.HoiLangWeight : 0.0;
        double luxuryPenalty = ComputeLuxurySpendPenalty(ctx, action.LuxuryPayment);

        // Avoid over-building roads when we already have plenty of open spots and no chain race
        int builtPaths = ctx.Pub.PathPieces.Count(p => p.OwnerId == ctx.Self.Id);
        double overbuildPenalty = builtPaths >= 6 && !ctx.ActiveHoiLangs.Contains(HoiLangType.DuongLangDaiNhat) ? 18.0 : 0.0;

        return (34.0 + expansion * 0.65 + chainBonus - overbuildPenalty) * Personality.RoadWeight - luxuryPenalty;
    }

    protected virtual double ScoreBuildBoat(ScoreContext ctx, BuildBoatAction action)
    {
        double expansion = ScoreEdgeExpansion(action.EdgeId, ctx.Pub, ctx.Self.Id, ctx.TilesById, ctx.MyResources, Personality);
        double chainBonus = ctx.ActiveHoiLangs.Contains(HoiLangType.DuongLangDaiNhat) ? 30.0 * Personality.HoiLangWeight : 6.0;
        double riverBonus = ctx.ActiveHoiLangs.Contains(HoiLangType.LangVenSong) ? 28.0 * Personality.HoiLangWeight : 0.0;
        double discountBonus = ctx.Self.DinhBenefits.Contains(DinhBenefit.BenThuyen) ? 14.0 : 0.0;
        double luxuryPenalty = ComputeLuxurySpendPenalty(ctx, action.LuxuryPayment);

        int builtPaths = ctx.Pub.PathPieces.Count(p => p.OwnerId == ctx.Self.Id);
        double overbuildPenalty = builtPaths >= 5 &&
                                  !ctx.ActiveHoiLangs.Contains(HoiLangType.DuongLangDaiNhat) &&
                                  !ctx.ActiveHoiLangs.Contains(HoiLangType.LangVenSong)
            ? 24.0
            : 0.0;

        return (40.0 + expansion * 0.70 + chainBonus + riverBonus + discountBonus - overbuildPenalty) * Personality.BoatWeight - luxuryPenalty;
    }

    protected virtual double ScoreBuildDike(ScoreContext ctx, BuildDikeAction action)
    {
        if (!ctx.TilesById.TryGetValue(action.TileId, out PublicTileView? tile))
        {
            return 5.0;
        }

        int pips = tile.NumberToken.HasValue ? ctx.Pub.Config.GetDicePips(tile.NumberToken.Value) : 0;
        double hoiLangBonus = ctx.ActiveHoiLangs.Contains(HoiLangType.GiuDe) ? 32.0 * Personality.HoiLangWeight : 0.0;
        double luxuryPenalty = ComputeLuxurySpendPenalty(ctx, action.LuxuryPayment);

        // High value when protecting 5/6/8/9 hexes or chasing GiuDe
        return (18.0 + pips * 6.5 + hoiLangBonus) * Personality.DikeWeight - luxuryPenalty;
    }

    protected virtual double ScoreBuyHuongUoc(ScoreContext ctx, BuyHuongUocAction action)
    {
        double hoiLangBonus = ctx.ActiveHoiLangs.Contains(HoiLangType.DoiTuanPhu) ? 16.0 * Personality.HoiLangWeight : 0.0;
        double luxuryPenalty = ComputeLuxurySpendPenalty(ctx, action.LuxuryPayment);
        double lateGameBonus = ctx.Self.PublicVp >= 7 ? 14.0 : 0.0;

        return (46.0 + hoiLangBonus + lateGameBonus) * Personality.HuongUocWeight - luxuryPenalty;
    }

    protected virtual double ScorePlayHuongUoc(ScoreContext ctx, PlayHuongUocAction action)
    {
        HuongUocHandCardView? card = ctx.View.MyHand.HuongUocCards.FirstOrDefault(c => c.InstanceId == action.CardInstanceId);
        if (card is null) return -10.0;

        double score = card.Type switch
        {
            HuongUocType.TuanPhu =>
                (action.TargetTileId is not null
                    ? ScoreNuocLonTarget(action.TargetTileId, ctx.Pub, ctx.Self.Id, ctx.TilesById, ctx.MyNeeds, LeaderNuocLonThresholdVp)
                    : 0.0) +
                (ctx.ActiveHoiLangs.Contains(HoiLangType.DoiTuanPhu) ? 26.0 * Personality.HoiLangWeight : 12.0),

            HuongUocType.DongKhoi => ScoreResourceGainCard(ctx, action.ChosenResources, baseValue: 55.0),
            HuongUocType.GiupNhau => ScoreResourceGainCard(ctx, action.ChosenResources, baseValue: 40.0),
            HuongUocType.KhuyenHoc => 65.0 * Personality.HuongUocWeight,
            HuongUocType.MoDuong => 64.0 + (action.TargetEdgeIds?.Count ?? 0) * 14.0,
            HuongUocType.DapDeKhan => 50.0 + (ctx.ActiveHoiLangs.Contains(HoiLangType.GiuDe) ? 35.0 : 0.0),
            HuongUocType.ThuMua => ScoreThuMuaCard(ctx, action.ChosenResources),
            HuongUocType.MuaVang => ScoreMuaVangCard(ctx, action.ChosenNumber),
            _ => 20.0
        };

        // In RollDice phase, prefer rolling unless card is a strong pre-roll play (TuanPhu off our tile / MuaVang)
        if (ctx.Pub.Phase == TurnPhase.RollDice && card.Type != HuongUocType.TuanPhu)
        {
            score -= 22.0;
        }

        return score;
    }

    private double ScoreResourceGainCard(ScoreContext ctx, IReadOnlyList<ResourceType>? chosen, double baseValue)
    {
        if (chosen is null || chosen.Count == 0) return baseValue;
        double bonus = 0.0;
        foreach (ResourceType res in chosen)
        {
            bonus += ctx.MyNeeds.GetValueOrDefault(res, 0) > 0 ? 18.0 : 4.0;
        }

        return baseValue + bonus;
    }

    private double ScoreThuMuaCard(ScoreContext ctx, IReadOnlyList<ResourceType>? chosen)
    {
        if (chosen is null || chosen.Count == 0) return 25.0;
        ResourceType res = chosen[0];
        int opponentsWithCards = ctx.Pub.Players.Count(p => p.Id != ctx.Self.Id && p.TotalRawCards >= 2);
        double needBonus = ctx.MyNeeds.GetValueOrDefault(res, 0) > 0 ? 22.0 : 8.0;
        return 30.0 + opponentsWithCards * 12.0 + needBonus;
    }

    private double ScoreMuaVangCard(ScoreContext ctx, int? chosenNumber)
    {
        if (!chosenNumber.HasValue) return -20.0;
        int yield = EstimateYieldForNumber(ctx, chosenNumber.Value);
        if (yield <= 0) return -30.0;
        return 24.0 + yield * 24.0;
    }

    protected static int EstimateYieldForNumber(ScoreContext ctx, int number)
    {
        int totalYield = 0;
        foreach (PublicTileView tile in ctx.Pub.Tiles)
        {
            if (tile.HasNuocLon || tile.NumberToken != number || tile.TileType == TileType.DongHoang)
                continue;
            if (!Topology.TileVertices.TryGetValue(tile.TileId, out IReadOnlyList<string>? verts))
                continue;

            foreach (PublicBuildingView b in ctx.Pub.Buildings)
            {
                if (b.OwnerId == ctx.Self.Id && verts.Contains(b.VertexId))
                {
                    totalYield += b.BuildingKind == "Dinh" ? 2 : 1;
                }
            }
        }

        return totalYield;
    }

    protected virtual double ScoreBankTrade(ScoreContext ctx, BankTradeAction action)
    {
        int haveGive = ctx.View.MyHand.Raw.GetValueOrDefault(action.GiveResource, 0);
        int needGiveQty = ctx.MyNeeds.GetValueOrDefault(action.GiveResource, 0);
        bool needReceive = ctx.MyNeeds.GetValueOrDefault(action.ReceiveResource, 0) > 0;
        int ratio = (ctx.Self.ClanId == ClanId.ThuongLai || ctx.Self.DinhBenefits.Contains(DinhBenefit.ChoLang))
            ? ctx.Pub.Config.ReducedMarketRatio
            : ctx.Pub.Config.DefaultMarketRatio;

        if (needGiveQty > 0 && haveGive - ratio < needGiveQty)
        {
            return -25.0;
        }

        int handTotal = ctx.Self.TotalRawCards + ctx.Self.TotalGoodsCards;
        int limit = ctx.Self.DinhBenefits.Contains(DinhBenefit.KhoThoc)
            ? ctx.Pub.Config.KhoThocHandDiscardLimit
            : ctx.Pub.Config.DefaultHandDiscardLimit;
        int totalDeficit = ctx.MyNeeds.Values.Sum();
        bool spoilingFish = action.GiveResource == ResourceType.Ca &&
                            ctx.Self.ClanId != ClanId.ChaiLuoi &&
                            ctx.View.MyHand.CaSpoiling > 0;

        // Bank trades burn (ratio - 1) cards; only execute when it immediately unlocks a build,
        // prevents 7-discard / fish spoilage, or clears a deep surplus.
        bool completesBuildNow = needReceive && totalDeficit <= 1;
        bool avoidsOverflow = handTotal > limit;
        bool deepSurplus = needReceive && haveGive >= ratio + 2;

        if (!completesBuildNow && !avoidsOverflow && !spoilingFish && !deepSurplus)
        {
            return 10.0;
        }

        double score = completesBuildNow ? 52.0 * Personality.MarketTradeWeight : 26.0 * Personality.MarketTradeWeight;
        if (avoidsOverflow)
        {
            score += 24.0;
        }

        if (spoilingFish)
        {
            score += 22.0;
        }

        return score;
    }

    protected virtual double ScoreLuxuryTrade(ScoreContext ctx, LuxuryTradeAction action)
    {
        // Only convert luxury goods (worth 2 raw in build or 1/3 VP) into 3 raw when it unlocks a build
        // or we already exceed the 6-good VP cap.
        int currentGoods = ctx.Self.TotalGoodsCards;
        int maxVpGoods = ctx.Pub.Config.MaxGoodsVictoryPoints * ctx.Pub.Config.GoodsPerVictoryPoint;
        bool aboveVpCap = currentGoods > maxVpGoods;
        bool breaksVpTier = currentGoods > 0 && currentGoods <= maxVpGoods && currentGoods % ctx.Pub.Config.GoodsPerVictoryPoint == 0;
        double holdPenalty = (breaksVpTier ? 48.0 : 18.0) * Personality.LuxuryHoldWeight;

        int usefulCards = 0;
        foreach ((ResourceType res, int qty) in action.ReceiveResources)
        {
            usefulCards += Math.Min(qty, ctx.MyNeeds.GetValueOrDefault(res, 0));
        }

        int totalDeficit = ctx.MyNeeds.Values.Sum();
        bool completesBuild = usefulCards > 0 && usefulCards >= totalDeficit;
        if (!completesBuild && !aboveVpCap && usefulCards < 3)
        {
            return 8.0;
        }

        return usefulCards * 20.0 * Math.Min(1.5, Personality.MarketTradeWeight) + (completesBuild ? 18.0 : 0.0) - holdPenalty;
    }

    protected virtual double ScoreChoPhienMarketTrade(ScoreContext ctx, ChoPhienMarketTradeAction action)
    {
        // 2:1 ratio is super favorable whenever receiving a needed resource
        bool needReceive = ctx.MyNeeds.GetValueOrDefault(action.ReceiveResource, 0) > 0;
        bool needGive = ctx.MyNeeds.GetValueOrDefault(action.GiveResource, 0) > 0;
        if (needGive && ctx.View.MyHand.Raw.GetValueOrDefault(action.GiveResource, 0) <= 2)
        {
            return -10.0;
        }

        double score = (needReceive ? 58.0 : 16.0) * Personality.MarketTradeWeight;
        if (action.GiveResource == ResourceType.Ca && ctx.Self.ClanId != ClanId.ChaiLuoi && ctx.View.MyHand.CaSpoiling > 0)
        {
            score += 20.0;
        }

        return score;
    }

    protected virtual double ScoreRespondTrade(ScoreContext ctx, RespondTradeAction action)
    {
        PublicTradeOfferView? offer = ctx.Pub.TradeOffers.FirstOrDefault(o => o.Id == action.OfferId);
        if (offer is null)
        {
            return action.Accept ? -50.0 : 50.0;
        }

        bool accept = ShouldAcceptTradeOffer(ctx.View, offer, Personality, LeaderTradeDeclineVp);
        return action.Accept == accept ? 80.0 : -80.0;
    }

    protected virtual double ScoreEndPhase(ScoreContext ctx)
    {
        // Positive baseline so bot ends Trade/BuildAndAction instead of taking negative-value trades/actions
        return ctx.Pub.Phase == TurnPhase.Trade ? 20.0 : 12.0;
    }

    protected double ComputeLuxurySpendPenalty(ScoreContext ctx, IReadOnlyDictionary<GoodsType, int>? luxuryPayment)
    {
        if (luxuryPayment is null || luxuryPayment.Count == 0) return 0.0;
        int spent = luxuryPayment.Values.Sum();
        int current = ctx.Self.TotalGoodsCards;
        int beforeVp = Math.Min(ctx.Pub.Config.MaxGoodsVictoryPoints, current / ctx.Pub.Config.GoodsPerVictoryPoint);
        int afterVp = Math.Min(ctx.Pub.Config.MaxGoodsVictoryPoints, Math.Max(0, current - spent) / ctx.Pub.Config.GoodsPerVictoryPoint);
        double vpDropPenalty = (beforeVp - afterVp) * 42.0;
        return (spent * 8.0 + vpDropPenalty) * Personality.LuxuryHoldWeight;
    }

    protected sealed record ScoreContext(
        PlayerView View,
        PublicGameState Pub,
        PublicPlayerView Self,
        IReadOnlyDictionary<string, PublicTileView> TilesById,
        HashSet<ResourceType> MyResources,
        Dictionary<ResourceType, int> MyNeeds,
        HashSet<HoiLangType> ActiveHoiLangs);
}
