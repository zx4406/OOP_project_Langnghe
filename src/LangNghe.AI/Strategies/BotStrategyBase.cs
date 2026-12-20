using LangNghe.AI.Personalities;
using LangNghe.Core.Common;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;

namespace LangNghe.AI.Strategies;

/// <summary>
/// Shared tactical evaluation utilities for bot strategies operating strictly on PlayerView.
/// </summary>
public abstract class BotStrategyBase : IBotPlayer
{
    protected static readonly BoardTopology Topology = BoardTopology.Standard;

    protected BotStrategyBase(BotPersonality personality)
    {
        Personality = personality ?? throw new ArgumentNullException(nameof(personality));
    }

    public abstract string DifficultyKey { get; }
    public BotPersonality Personality { get; }

    public abstract GameAction ChooseAction(PlayerView view, IRng rng);

    protected static PublicPlayerView GetSelf(PlayerView view) =>
        view.PublicState.Players.First(p => p.Id == view.ViewerPlayerId);

    protected static Dictionary<string, PublicTileView> IndexTiles(PublicGameState pub) =>
        pub.Tiles.ToDictionary(t => t.TileId, StringComparer.Ordinal);

    protected static HashSet<string> IndexRiverEdges(PublicGameState pub) =>
        new(pub.RiverEdgeIds, StringComparer.Ordinal);

    protected static double ScoreVertexProduction(
        string vertexId,
        PublicGameState pub,
        IReadOnlyDictionary<string, PublicTileView> tilesById,
        HashSet<ResourceType> existingResources,
        BotPersonality personality)
    {
        if (!Topology.Vertices.TryGetValue(vertexId, out VertexTopology? vertex))
        {
            return 0.0;
        }

        double pipScore = 0.0;
        var coveredHere = new HashSet<ResourceType>();
        bool touchesRiver = vertex.AdjacentEdgeIds.Any(eid => pub.RiverEdgeIds.Contains(eid));

        foreach (string tileId in vertex.AdjacentTileIds)
        {
            if (!tilesById.TryGetValue(tileId, out PublicTileView? tile)) continue;
            if (tile.TileType == TileType.DongHoang || !tile.NumberToken.HasValue) continue;

            int pips = pub.Config.GetDicePips(tile.NumberToken.Value);
            ResourceType? res = tile.TileType.ToResourceType();
            double resWeight = res.HasValue ? personality.ResourceBias.GetValueOrDefault(res.Value, 1.0) : 1.0;

            // Normalize pips (5/36 down to 1/36) into intuitive score points
            pipScore += (pips / 36.0) * 100.0 * resWeight;
            if (res.HasValue)
            {
                coveredHere.Add(res.Value);
            }
        }

        int newResourceTypes = coveredHere.Count(r => !existingResources.Contains(r));
        double diversityBonus = newResourceTypes * 7.5 + coveredHere.Count * 2.5;

        // Extra bonus if BachNghe HoiLang is active and this vertex increases diversity toward 4
        bool bachNgheActive = pub.ActiveHoiLangs.Any(h => h.Type == HoiLangType.BachNghe && h.HolderPlayerId is null);
        if (bachNgheActive && newResourceTypes > 0 && existingResources.Count < 4)
        {
            diversityBonus += newResourceTypes * 4.5 * personality.HoiLangWeight;
        }

        // River proximity bonus for river/boat clans and LangVenSong HoiLang
        double riverBonus = 0.0;
        if (touchesRiver)
        {
            bool langVenSongActive = pub.ActiveHoiLangs.Any(h => h.Type == HoiLangType.LangVenSong && h.HolderPlayerId is null);
            riverBonus = 3.0 * personality.BoatWeight + (langVenSongActive ? 4.0 * personality.HoiLangWeight : 0.0);
        }

        return pipScore + diversityBonus + riverBonus;
    }

    protected static HashSet<ResourceType> GetPlayerCoveredResources(
        string playerId,
        PublicGameState pub,
        IReadOnlyDictionary<string, PublicTileView> tilesById)
    {
        var covered = new HashSet<ResourceType>();
        foreach (PublicBuildingView b in pub.Buildings)
        {
            if (b.OwnerId != playerId) continue;
            if (!Topology.Vertices.TryGetValue(b.VertexId, out VertexTopology? v)) continue;
            foreach (string tileId in v.AdjacentTileIds)
            {
                if (tilesById.TryGetValue(tileId, out PublicTileView? tile) &&
                    tile.TileType.ToResourceType() is ResourceType res)
                {
                    covered.Add(res);
                }
            }
        }

        return covered;
    }

    protected static Dictionary<ResourceType, int> ComputePriorityBuildNeeds(PlayerView view, BotPersonality personality)
    {
        PublicGameState pub = view.PublicState;
        PublicPlayerView self = GetSelf(view);
        GameConfig cfg = pub.Config;

        var targets = new List<(IReadOnlyDictionary<ResourceType, int> Cost, double Weight)>();

        if (self.Stock.GetValueOrDefault(PieceStockType.Dinh, 0) > 0 &&
            pub.Buildings.Any(b => b.OwnerId == self.Id && b.BuildingKind == "Nha"))
        {
            targets.Add((cfg.Costs.Dinh, 3.0 * personality.DinhWeight));
        }

        if (self.Stock.GetValueOrDefault(PieceStockType.Nha, 0) > 0)
        {
            targets.Add((cfg.Costs.Nha, 2.8 * personality.NhaWeight));
        }

        if (self.Stock.GetValueOrDefault(PieceStockType.XuongNghe, 0) > 0 &&
            pub.Buildings.Any(b => b.OwnerId == self.Id && !b.HasXuongNghe))
        {
            IReadOnlyDictionary<ResourceType, int> xCost = self.ClanId == ClanId.ThoCa
                ? cfg.Costs.XuongNgheThoCa
                : cfg.Costs.XuongNghe;
            targets.Add((xCost, 2.0 * personality.XuongNgheWeight));
        }

        if (self.Stock.GetValueOrDefault(PieceStockType.Boat, 0) > 0)
        {
            IReadOnlyDictionary<ResourceType, int> bCost = self.DinhBenefits.Contains(DinhBenefit.BenThuyen)
                ? cfg.Costs.BoatWithBenThuyen
                : cfg.Costs.Boat;
            targets.Add((bCost, 1.3 * personality.BoatWeight));
        }

        if (self.Stock.GetValueOrDefault(PieceStockType.Road, 0) > 0)
        {
            targets.Add((cfg.Costs.Road, 1.2 * personality.RoadWeight));
        }

        // Pick closest high-value build (smallest deficit weighted by value)
        IReadOnlyDictionary<ResourceType, int>? bestCost = null;
        double bestScore = double.NegativeInfinity;
        foreach ((IReadOnlyDictionary<ResourceType, int> cost, double weight) in targets)
        {
            int deficit = ComputeDeficit(view.MyHand.Raw, cost);
            double candidateScore = weight * 10.0 - deficit * 4.5;
            if (candidateScore > bestScore)
            {
                bestScore = candidateScore;
                bestCost = cost;
            }
        }

        var needs = new Dictionary<ResourceType, int>();
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            int needed = bestCost is not null ? bestCost.GetValueOrDefault(res, 0) : 0;
            int have = view.MyHand.Raw.GetValueOrDefault(res, 0);
            needs[res] = Math.Max(0, needed - have);
        }

        return needs;
    }

    protected static int ComputeDeficit(
        IReadOnlyDictionary<ResourceType, int> have,
        IReadOnlyDictionary<ResourceType, int> cost)
    {
        int deficit = 0;
        foreach ((ResourceType res, int need) in cost)
        {
            int cur = have.GetValueOrDefault(res, 0);
            if (cur < need) deficit += need - cur;
        }

        return deficit;
    }

    protected static DiscardCardsAction BuildSmartDiscardAction(PlayerView view, BotPersonality personality)
    {
        int required = view.RequiredDiscardCount;
        PublicPlayerView self = GetSelf(view);
        bool fishImmune = self.ClanId == ClanId.ChaiLuoi;

        Dictionary<ResourceType, int> needs = ComputePriorityBuildNeeds(view, personality);
        var rawDiscard = new Dictionary<ResourceType, int>();
        var goodsDiscard = new Dictionary<GoodsType, int>();

        // Score each resource by how expendable it is (higher = discard first)
        var rawOrder = Enum.GetValues<ResourceType>()
            .Where(r => !(fishImmune && r == ResourceType.Ca))
            .OrderByDescending(r =>
            {
                int count = view.MyHand.Raw.GetValueOrDefault(r, 0);
                int need = needs.GetValueOrDefault(r, 0);
                double surplus = Math.Max(0, count - need);
                double spoilingBoost = r == ResourceType.Ca && !fishImmune ? view.MyHand.CaSpoiling * 3.0 : 0.0;
                double biasPenalty = personality.ResourceBias.GetValueOrDefault(r, 1.0);
                return surplus * 4.0 + spoilingBoost - need * 5.0 - biasPenalty;
            })
            .ToArray();

        int remaining = required;

        // First pass: discard surplus above immediate need
        foreach (ResourceType res in rawOrder)
        {
            if (remaining <= 0) break;
            int have = view.MyHand.Raw.GetValueOrDefault(res, 0);
            int surplus = Math.Max(0, have - Math.Max(1, needs.GetValueOrDefault(res, 0)));
            int take = Math.Min(surplus, remaining);
            if (take > 0)
            {
                rawDiscard[res] = take;
                remaining -= take;
            }
        }

        // Second pass: discard any remaining eligible raw cards
        foreach (ResourceType res in rawOrder)
        {
            if (remaining <= 0) break;
            int have = view.MyHand.Raw.GetValueOrDefault(res, 0) - rawDiscard.GetValueOrDefault(res, 0);
            int take = Math.Min(have, remaining);
            if (take > 0)
            {
                rawDiscard[res] = rawDiscard.GetValueOrDefault(res, 0) + take;
                remaining -= take;
            }
        }

        // Last resort: discard luxury goods (lowest bias first)
        if (remaining > 0)
        {
            foreach (GoodsType g in Enum.GetValues<GoodsType>()
                         .OrderBy(gt => personality.GoodsBias.GetValueOrDefault(gt, 1.0)))
            {
                if (remaining <= 0) break;
                int have = view.MyHand.Goods.GetValueOrDefault(g, 0);
                int take = Math.Min(have, remaining);
                if (take > 0)
                {
                    goodsDiscard[g] = take;
                    remaining -= take;
                }
            }
        }

        return new DiscardCardsAction(
            view.ViewerPlayerId,
            rawDiscard,
            goodsDiscard.Count > 0 ? goodsDiscard : null);
    }

    protected static double ScoreNuocLonTarget(
        string tileId,
        PublicGameState pub,
        string selfId,
        IReadOnlyDictionary<string, PublicTileView> tilesById,
        IReadOnlyDictionary<ResourceType, int> myNeeds,
        int leaderThresholdVp = 6)
    {
        if (!tilesById.TryGetValue(tileId, out PublicTileView? tile))
        {
            return -100.0;
        }

        int pips = tile.NumberToken.HasValue ? pub.Config.GetDicePips(tile.NumberToken.Value) : 0;
        var playerById = pub.Players.ToDictionary(p => p.Id, StringComparer.Ordinal);
        double maxOpponentThreat = pub.Players
            .Where(p => p.Id != selfId && p.Presence != PlayerPresence.Abandoned)
            .Select(p => p.PublicVp + p.TotalGoodsCards * 0.45)
            .DefaultIfEmpty(0.0)
            .Max();

        double score = 0.0;
        if (Topology.TileVertices.TryGetValue(tileId, out IReadOnlyList<string>? verts))
        {
            foreach (PublicBuildingView b in pub.Buildings)
            {
                if (!verts.Contains(b.VertexId)) continue;
                int yield = b.BuildingKind == "Dinh" ? 2 : 1;
                if (b.OwnerId == selfId)
                {
                    // Strongly avoid flooding our own productive hexes
                    score -= (pips + 2) * yield * 9.0;
                }
                else if (playerById.TryGetValue(b.OwnerId, out PublicPlayerView? opp) &&
                         opp.Presence != PlayerPresence.Abandoned)
                {
                    double oppThreat = opp.PublicVp + opp.TotalGoodsCards * 0.45;
                    double threatMult = oppThreat >= maxOpponentThreat - 0.1 ? 2.6 : 1.0;
                    if (opp.PublicVp >= leaderThresholdVp) threatMult += 1.4;
                    score += (pips + 1) * yield * 5.0 * threatMult;
                }
            }
        }

        // Alluvial bonus (Phu sa): receive 1 card matching the newly flooded tile
        if (tile.TileType.ToResourceType() is ResourceType res &&
            pub.Bank.RawSupply.GetValueOrDefault(res, 0) > 0)
        {
            score += myNeeds.GetValueOrDefault(res, 0) > 0 ? 11.0 : 3.0;
        }

        return score;
    }

    protected static bool ShouldAcceptTradeOffer(
        PlayerView view,
        PublicTradeOfferView offer,
        BotPersonality personality,
        int maxProposerVpExclusive = 8)
    {
        PublicPlayerView? proposer = view.PublicState.Players.FirstOrDefault(p => p.Id == offer.FromPlayerId);
        if (proposer is null || proposer.PublicVp >= maxProposerVpExclusive)
        {
            // GDD 14.2: Decline if proposer has >= 8 VP
            return false;
        }

        // Never give away luxury goods for raw cards unless we get strong value
        int giveCards = offer.GiveRaw.Values.Sum() + offer.GiveGoods.Values.Sum() * 2;
        int wantCards = offer.WantRaw.Values.Sum() + offer.WantGoods.Values.Sum() * 2;
        if (wantCards > giveCards + 1)
        {
            return false;
        }

        // Check if accepting reduces our deficit toward our priority build
        Dictionary<ResourceType, int> needsBefore = ComputePriorityBuildNeeds(view, personality);
        int needMet = 0;
        foreach ((ResourceType res, int qty) in offer.GiveRaw)
        {
            if (needsBefore.GetValueOrDefault(res, 0) > 0)
            {
                needMet += Math.Min(qty, needsBefore[res]);
            }
        }

        // Ensure we aren't giving away resources we strictly need for that same build
        int neededLost = 0;
        foreach ((ResourceType res, int qty) in offer.WantRaw)
        {
            int have = view.MyHand.Raw.GetValueOrDefault(res, 0);
            int remainingAfter = have - qty;
            if (needsBefore.GetValueOrDefault(res, 0) > 0 || remainingAfter < 0)
            {
                neededLost += qty;
            }
        }

        if (needMet <= 0 && offer.GiveGoods.Values.Sum() == 0)
        {
            return false;
        }

        return needMet > neededLost || (offer.GiveGoods.Values.Sum() > 0 && offer.WantGoods.Values.Sum() == 0);
    }

    protected static double ScoreEdgeExpansion(
        string edgeId,
        PublicGameState pub,
        string selfId,
        IReadOnlyDictionary<string, PublicTileView> tilesById,
        HashSet<ResourceType> myResources,
        BotPersonality personality)
    {
        if (!Topology.Edges.TryGetValue(edgeId, out EdgeTopology? edge))
        {
            return 0.0;
        }

        var occupiedVertices = new HashSet<string>(pub.Buildings.Select(b => b.VertexId), StringComparer.Ordinal);
        double bestEndpointScore = 0.0;

        foreach (string endpoint in new[] { edge.VertexA, edge.VertexB })
        {
            if (occupiedVertices.Contains(endpoint)) continue;
            if (!Topology.Vertices.TryGetValue(endpoint, out VertexTopology? v)) continue;

            // Check distance rule
            bool validBuildSpot = !v.AdjacentVertexIds.Any(adj => occupiedVertices.Contains(adj));
            if (validBuildSpot)
            {
                double vScore = ScoreVertexProduction(endpoint, pub, tilesById, myResources, personality);
                bestEndpointScore = Math.Max(bestEndpointScore, vScore);
            }
            else
            {
                // One hop further
                foreach (string hop in v.AdjacentVertexIds)
                {
                    if (occupiedVertices.Contains(hop)) continue;
                    if (!Topology.Vertices.TryGetValue(hop, out VertexTopology? hv)) continue;
                    if (!hv.AdjacentVertexIds.Any(adj => occupiedVertices.Contains(adj)))
                    {
                        double hopScore = ScoreVertexProduction(hop, pub, tilesById, myResources, personality) * 0.55;
                        bestEndpointScore = Math.Max(bestEndpointScore, hopScore);
                    }
                }
            }
        }

        return bestEndpointScore;
    }
}
