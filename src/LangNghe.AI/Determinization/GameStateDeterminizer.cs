using LangNghe.Core.Cards;
using LangNghe.Core.Cards.HoiLang;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Clans;
using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Views;

namespace LangNghe.AI.Determinization;

/// <summary>
/// Reconstructs plausible hypothetical GameState snapshots solely from a PlayerView and IRng
/// by randomly distributing unknown cards among opponents and the HuongUoc deck (GDD Section 14.4).
/// Preserves all public board/player/bank/HoiLang state and the bot's exact private hand.
/// </summary>
public sealed class GameStateDeterminizer
{
    private readonly HuongUocFactory _huongUocFactory;
    private readonly BoardTopology _topology;

    public GameStateDeterminizer(HuongUocFactory? huongUocFactory = null, BoardTopology? topology = null)
    {
        _huongUocFactory = huongUocFactory ?? HuongUocFactory.CreateDefault();
        _topology = topology ?? BoardTopology.Standard;
    }

    public GameState Determinize(PlayerView view, IRng rng)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(rng);

        PublicGameState pub = view.PublicState;
        GameConfig config = pub.Config;

        Board board = ReconstructBoard(pub);
        Bank bank = Bank.Restore(
            pub.Bank.RawSupply,
            pub.Bank.GoodsSupply,
            config.BankRawSupply,
            config.BankGoodsSupply);

        int currentPlayerIndex = FindPlayerIndex(pub.Players, pub.CurrentPlayerId);
        TurnState turnState = ReconstructTurnState(pub, currentPlayerIndex);

        List<ResourceType> unknownRawPool = BuildUnknownRawPool(pub, view.MyHand, rng);
        List<GoodsType> unknownGoodsPool = BuildUnknownGoodsPool(pub, view.MyHand, rng);
        List<HuongUocType> unknownHuongUocPool = BuildUnknownHuongUocPool(pub, view.MyHand, rng);

        int rawCursor = 0;
        int goodsCursor = 0;
        int cardCursor = 0;
        int oppCardSeq = 1;

        var players = new List<Player>(pub.Players.Count);
        foreach (PublicPlayerView pp in pub.Players)
        {
            var player = new Player(
                pp.Id,
                pp.Name,
                pp.Color,
                Clan.FromId(pp.ClanId),
                config.PlayerStock,
                pp.IsBot);

            bool huongUocPlayedThisTurn = pp.Id == view.ViewerPlayerId && view.HuongUocPlayedThisTurn;
            SynchronizePlayerStockAndCounters(player, pp, config.PlayerStock, huongUocPlayedThisTurn);

            if (pp.Id == view.ViewerPlayerId)
            {
                PopulateViewerHand(player.Hand, view.MyHand, turnState.TurnNumber);
            }
            else
            {
                PopulateOpponentHand(
                    player.Hand,
                    pp,
                    unknownRawPool,
                    ref rawCursor,
                    unknownGoodsPool,
                    ref goodsCursor,
                    unknownHuongUocPool,
                    ref cardCursor,
                    ref oppCardSeq,
                    turnState.TurnNumber,
                    rng);
            }

            players.Add(player);
        }

        Deck<HuongUocCard> deck = BuildRemainingDeck(
            pub.Bank.HuongUocRemaining,
            unknownHuongUocPool,
            ref cardCursor,
            rng);

        var hoiLangSlots = pub.ActiveHoiLangs
            .Select(slot => new HoiLangSlot(
                HoiLangCard.FromType(slot.Type),
                slot.HolderPlayerId,
                slot.HolderMetric))
            .ToList();

        var state = new GameState(
            pub.GameId,
            seed: rng.Next(1, int.MaxValue),
            config,
            board,
            bank,
            players,
            turnState,
            deck,
            hoiLangSlots,
            rng.Clone());

        foreach (PublicTradeOfferView offer in pub.TradeOffers)
        {
            if (offer.Status == TradeOfferStatus.Pending)
            {
                state.AddTradeOffer(new TradeOffer(
                    offer.Id,
                    offer.FromPlayerId,
                    offer.ToPlayerId,
                    offer.GiveRaw,
                    offer.GiveGoods,
                    offer.WantRaw,
                    offer.WantGoods,
                    turnState.TurnNumber,
                    offer.Status,
                    offer.DeclinedByPlayerIds));
            }
        }

        if (!string.IsNullOrWhiteSpace(pub.WinnerId))
        {
            state.SetWinner(pub.WinnerId);
        }

        return state;
    }

    /// <summary>
    /// Creates cloned determinized states suitable for bounded Monte Carlo rollouts.
    /// </summary>
    public IReadOnlyList<GameState> CreateRolloutSamples(PlayerView view, IRng rng, int sampleCount)
    {
        if (sampleCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleCount), "sampleCount must be positive.");
        }

        var samples = new List<GameState>(sampleCount);
        for (int i = 0; i < sampleCount; i++)
        {
            GameState determinized = Determinize(view, rng);
            samples.Add(determinized.Clone());
        }

        return samples;
    }

    private Board ReconstructBoard(PublicGameState pub)
    {
        var tiles = pub.Tiles
            .Select(t => new Tile(t.TileId, new AxialCoord(t.Q, t.R), t.TileType, t.NumberToken))
            .ToList();

        string nuocLonTileId = pub.Tiles.FirstOrDefault(t => t.HasNuocLon)?.TileId
            ?? pub.Tiles.First(t => t.TileType == TileType.DongHoang).TileId;

        var board = new Board(_topology, tiles, pub.RiverEdgeIds, nuocLonTileId);

        foreach (PublicBuildingView b in pub.Buildings)
        {
            Building building = b.BuildingKind == "Dinh" && b.Benefit.HasValue
                ? new Dinh(b.VertexId, b.OwnerId, b.Benefit.Value, b.HasXuongNghe, b.XuongNgheUsedThisTurn)
                : new Nha(b.VertexId, b.OwnerId, b.HasXuongNghe, b.XuongNgheUsedThisTurn);
            board.RestoreBuilding(building);
        }

        // Direct restoration preserves legitimately severed road/boat chains
        foreach (PublicPathPieceView p in pub.PathPieces)
        {
            bool isRiver = board.IsRiverEdge(p.EdgeId);
            PathPiece piece = (p.PieceKind == "Boat" || isRiver)
                ? new Boat(p.EdgeId, p.OwnerId)
                : new Road(p.EdgeId, p.OwnerId);
            board.RestorePathPiece(piece);
        }

        foreach (PublicTileView t in pub.Tiles)
        {
            if (t.HasDike && !string.IsNullOrWhiteSpace(t.DikeOwnerId) && t.TileId != board.NuocLonTileId)
            {
                board.RestoreDike(t.TileId, t.DikeOwnerId);
            }
        }

        return board;
    }

    private static TurnState ReconstructTurnState(PublicGameState pub, int currentPlayerIndex)
    {
        var turnState = new TurnState(TurnPhase.RollFirstPlayer, pub.Players.Select(p => p.Id));
        turnState.RestoreState(
            phase: pub.Phase,
            round: pub.Round,
            turnNumber: pub.TurnNumber,
            currentPlayerIndex: currentPlayerIndex,
            setupStepIndex: pub.SetupStepIndex,
            expectingSetupRoad: pub.ExpectingSetupRoad,
            pendingSetupAnchorVertexId: pub.PendingSetupAnchorVertexId,
            lastDice: pub.LastDice,
            choPhienMarketPlayerIndex: currentPlayerIndex,
            roundsCompletedSinceChoPhien: pub.RoundsCompletedSinceChoPhien,
            turnsCompletedInCurrentRound: pub.TurnsCompletedInCurrentRound,
            nextTurnPlayerIndexAfterChoPhien: currentPlayerIndex,
            pendingPlayers: pub.PendingPlayers);
        return turnState;
    }

    private static void SynchronizePlayerStockAndCounters(
        Player player,
        PublicPlayerView pp,
        PlayerStockConfig initialStock,
        bool huongUocPlayedThisTurn)
    {
        foreach (PieceStockType stockType in Enum.GetValues<PieceStockType>())
        {
            int initial = initialStock.GetInitialCount(stockType);
            int target = pp.Stock.GetValueOrDefault(stockType, initial);
            int used = Math.Max(0, initial - target);
            for (int i = 0; i < used; i++)
            {
                player.ConsumeStock(stockType);
            }
        }

        player.RestoreState(
            pp.Presence,
            pp.MissedTurns,
            pp.TuanPhuPlayed,
            pp.TotalMamCrafted,
            pp.TotalDikesBuilt,
            pp.MaxSingleRollProduction,
            huongUocPlayedThisTurn,
            pp.ChoPhienMarketTradesUsed);
    }

    private void PopulateViewerHand(Hand hand, PrivateHandView myHand, int determinizedTurnNumber)
    {
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            if (res == ResourceType.Ca) continue;
            int qty = myHand.Raw.GetValueOrDefault(res, 0);
            if (qty > 0) hand.AddRaw(res, qty);
        }

        // Restore exact spoiling vs fresh Ca without breaking Hand encapsulation
        if (myHand.CaSpoiling > 0)
        {
            hand.AddRaw(ResourceType.Ca, myHand.CaSpoiling);
            hand.RotateAndSpoilFish(isImmuneToSpoilage: false);
        }

        if (myHand.CaFresh > 0)
        {
            hand.AddRaw(ResourceType.Ca, myHand.CaFresh);
        }

        foreach ((GoodsType goods, int qty) in myHand.Goods)
        {
            if (qty > 0) hand.AddGoods(goods, qty);
        }

        foreach (HuongUocHandCardView cardView in myHand.HuongUocCards)
        {
            HuongUocCard card = _huongUocFactory.IsRegistered(cardView.CardKey)
                ? _huongUocFactory.Create(cardView.CardKey)
                : _huongUocFactory.Create(cardView.Type);
            int drawnTurn = cardView.DrawnThisTurn
                ? determinizedTurnNumber
                : Math.Max(0, determinizedTurnNumber - 1);
            hand.AddHuongUoc(new HuongUocHandEntry(cardView.InstanceId, card, drawnTurn, cardView.IsRevealed));
        }
    }

    private void PopulateOpponentHand(
        Hand hand,
        PublicPlayerView opponent,
        List<ResourceType> rawPool,
        ref int rawCursor,
        List<GoodsType> goodsPool,
        ref int goodsCursor,
        List<HuongUocType> cardPool,
        ref int cardCursor,
        ref int oppCardSeq,
        int determinizedTurnNumber,
        IRng rng)
    {
        ResourceType[] allRaw = Enum.GetValues<ResourceType>();
        for (int i = 0; i < opponent.TotalRawCards; i++)
        {
            ResourceType res = rawCursor < rawPool.Count
                ? rawPool[rawCursor++]
                : allRaw[rng.Next(allRaw.Length)];
            hand.AddRaw(res, 1);
        }

        GoodsType[] allGoods = Enum.GetValues<GoodsType>();
        for (int i = 0; i < opponent.TotalGoodsCards; i++)
        {
            GoodsType g = goodsCursor < goodsPool.Count
                ? goodsPool[goodsCursor++]
                : allGoods[rng.Next(allGoods.Length)];
            hand.AddGoods(g, 1);
        }

        HuongUocType[] allCards = Enum.GetValues<HuongUocType>();
        int drawnTurn = Math.Max(0, determinizedTurnNumber - 1);
        for (int i = 0; i < opponent.TotalHuongUocCards; i++)
        {
            HuongUocType cType = cardCursor < cardPool.Count
                ? cardPool[cardCursor++]
                : allCards[rng.Next(allCards.Length)];
            hand.AddHuongUoc(new HuongUocHandEntry(
                $"DET_HU_{oppCardSeq++}",
                _huongUocFactory.Create(cType),
                drawnTurn));
        }
    }

    private Deck<HuongUocCard> BuildRemainingDeck(
        int expectedDeckCount,
        List<HuongUocType> cardPool,
        ref int cardCursor,
        IRng rng)
    {
        var cards = new List<HuongUocCard>(expectedDeckCount);
        HuongUocType[] allTypes = Enum.GetValues<HuongUocType>();

        for (int i = 0; i < expectedDeckCount; i++)
        {
            HuongUocType type = cardCursor < cardPool.Count
                ? cardPool[cardCursor++]
                : allTypes[rng.Next(allTypes.Length)];
            cards.Add(_huongUocFactory.Create(type));
        }

        var deck = new Deck<HuongUocCard>(cards);
        deck.Shuffle(rng);
        return deck;
    }

    private static List<ResourceType> BuildUnknownRawPool(PublicGameState pub, PrivateHandView myHand, IRng rng)
    {
        var pool = new List<ResourceType>();
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            int initial = pub.Config.BankRawSupply.GetValueOrDefault(res, 0);
            int inBank = pub.Bank.RawSupply.GetValueOrDefault(res, 0);
            int inMyHand = myHand.Raw.GetValueOrDefault(res, 0);
            int unknown = Math.Max(0, initial - inBank - inMyHand);
            for (int i = 0; i < unknown; i++)
            {
                pool.Add(res);
            }
        }

        Shuffle(pool, rng);
        return pool;
    }

    private static List<GoodsType> BuildUnknownGoodsPool(PublicGameState pub, PrivateHandView myHand, IRng rng)
    {
        var pool = new List<GoodsType>();
        foreach (GoodsType g in Enum.GetValues<GoodsType>())
        {
            int initial = pub.Config.BankGoodsSupply.GetValueOrDefault(g, 0);
            int inBank = pub.Bank.GoodsSupply.GetValueOrDefault(g, 0);
            int inMyHand = myHand.Goods.GetValueOrDefault(g, 0);
            int unknown = Math.Max(0, initial - inBank - inMyHand);
            for (int i = 0; i < unknown; i++)
            {
                pool.Add(g);
            }
        }

        Shuffle(pool, rng);
        return pool;
    }

    private static List<HuongUocType> BuildUnknownHuongUocPool(PublicGameState pub, PrivateHandView myHand, IRng rng)
    {
        var remainingByType = new Dictionary<HuongUocType, int>();
        foreach ((HuongUocType type, int count) in pub.Config.HuongUocDeckCounts)
        {
            remainingByType[type] = count;
        }

        foreach (HuongUocHandCardView card in myHand.HuongUocCards)
        {
            if (remainingByType.TryGetValue(card.Type, out int current) && current > 0)
            {
                remainingByType[card.Type] = current - 1;
            }
        }

        int totalTuanPhuPlayed = pub.Players.Sum(p => p.TuanPhuPlayed);
        if (remainingByType.TryGetValue(HuongUocType.TuanPhu, out int tuanPhuLeft))
        {
            remainingByType[HuongUocType.TuanPhu] = Math.Max(0, tuanPhuLeft - totalTuanPhuPlayed);
        }

        var pool = new List<HuongUocType>();
        foreach ((HuongUocType type, int count) in remainingByType)
        {
            for (int i = 0; i < count; i++)
            {
                pool.Add(type);
            }
        }

        Shuffle(pool, rng);
        return pool;
    }

    private static int FindPlayerIndex(IReadOnlyList<PublicPlayerView> players, string playerId)
    {
        for (int i = 0; i < players.Count; i++)
        {
            if (players[i].Id == playerId)
            {
                return i;
            }
        }

        return 0;
    }

    private static void Shuffle<T>(List<T> items, IRng rng)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
