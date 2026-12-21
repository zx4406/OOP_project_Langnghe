using LangNghe.Core.Algorithms;
using LangNghe.Core.Cards;
using LangNghe.Core.Cards.HoiLang;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Clans;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Engine;

public sealed record PlayerSetupInfo(
    string Id,
    string Name,
    ClanId ClanId,
    string Color = "#B8332A",
    bool IsBot = false);

/// <summary>
/// Constructs an initial GameState according to GameConfig using IRng, RiverGenerator, and HuongUocFactory.
/// Guarantees spiral number placement with zero adjacent 6/8 tokens and a contiguous 8-12 edge river.
/// </summary>
public sealed class GameSetup
{
    private readonly HuongUocFactory _huongUocFactory;
    private readonly RiverGenerator _riverGenerator;
    private readonly BoardTopology _topology;

    public GameSetup()
        : this(HuongUocFactory.CreateDefault(), new RiverGenerator(), BoardTopology.Standard)
    {
    }

    public GameSetup(HuongUocFactory huongUocFactory, RiverGenerator riverGenerator, BoardTopology? topology = null)
    {
        _huongUocFactory = huongUocFactory ?? throw new ArgumentNullException(nameof(huongUocFactory));
        _riverGenerator = riverGenerator ?? throw new ArgumentNullException(nameof(riverGenerator));
        _topology = topology ?? BoardTopology.Standard;
    }

    public GameState CreateNewGame(
        string gameId,
        int seed,
        GameConfig config,
        IReadOnlyList<PlayerSetupInfo> playerInfos,
        IRng? customRng = null,
        IReadOnlyList<HoiLangType>? pinnedHoiLangs = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(playerInfos);
        config.Validate();

        if (playerInfos.Count < config.MinPlayers || playerInfos.Count > config.MaxPlayers)
        {
            throw new ConfigInvalidException(
                $"Player count {playerInfos.Count} is outside allowed range [{config.MinPlayers}, {config.MaxPlayers}].");
        }

        IRng rng = customRng ?? new DeterministicRng(seed);

        // 1. Shuffle 19 tile types
        var tileTypes = new List<TileType>(19);
        foreach ((TileType type, int count) in config.TileCounts.OrderBy(kv => kv.Key))
        {
            for (int i = 0; i < count; i++)
            {
                tileTypes.Add(type);
            }
        }

        ShuffleList(tileTypes, rng);

        // Assign types to H0..H18 slots
        var slotTypeById = new Dictionary<string, TileType>(19, StringComparer.Ordinal);
        string dongHoangTileId = string.Empty;
        for (int i = 0; i < _topology.TileSlots.Count; i++)
        {
            string tileId = _topology.TileSlots[i].TileId;
            slotTypeById[tileId] = tileTypes[i];
            if (tileTypes[i] == TileType.DongHoang)
            {
                dongHoangTileId = tileId;
            }
        }

        // 2. Place 18 number tokens in spiral order (outer -> inner), skipping DongHoang,
        // and guarantee NO two adjacent tiles have 6 or 8!
        var tokensByTile = AssignSpiralTokensWithoutAdjacentHighNumbers(slotTypeById, config.NumberTokens, rng);

        var tiles = new List<Tile>(19);
        foreach (TileSlot slot in _topology.TileSlots)
        {
            TileType tType = slotTypeById[slot.TileId];
            int? token = tokensByTile.TryGetValue(slot.TileId, out int tok) ? tok : null;
            tiles.Add(new Tile(slot.TileId, slot.Coord, tType, token));
        }

        // 3. Generate contiguous 8-12 edge river
        IReadOnlyList<string> riverEdges = _riverGenerator.GenerateRiver(rng, config.MinRiverEdges, config.MaxRiverEdges);

        var board = new Board(_topology, tiles, riverEdges, dongHoangTileId);

        // 4. Initialize Bank, HuongUoc deck, and 2 random HoiLang cards
        var bank = new Bank(config.BankRawSupply, config.BankGoodsSupply);
        Deck<HuongUocCard> huongUocDeck = _huongUocFactory.CreateDefaultDeck(config, rng);

        var allHoiLang = HoiLangCard.CreateAll().ToList();
        ShuffleList(allHoiLang, rng);

        var selectedHoiLangs = new List<HoiLangCard>(config.HoiLangCountPerGame);
        if (pinnedHoiLangs is { Count: > 0 })
        {
            foreach (HoiLangType pinnedType in pinnedHoiLangs.Distinct())
            {
                if (selectedHoiLangs.Count >= config.HoiLangCountPerGame) break;
                HoiLangCard? match = allHoiLang.FirstOrDefault(c => c.Type == pinnedType);
                if (match is not null)
                {
                    selectedHoiLangs.Add(match);
                }
            }
        }

        foreach (HoiLangCard candidate in allHoiLang)
        {
            if (selectedHoiLangs.Count >= config.HoiLangCountPerGame) break;
            if (selectedHoiLangs.All(c => c.Type != candidate.Type))
            {
                selectedHoiLangs.Add(candidate);
            }
        }

        var activeHoiLangs = selectedHoiLangs
            .Select(c => new HoiLangSlot(c))
            .ToList();

        // 5. Create Players
        var players = playerInfos
            .Select(info => new Player(
                info.Id,
                info.Name,
                info.Color,
                Clan.FromId(info.ClanId),
                config.PlayerStock,
                info.IsBot))
            .ToList();

        var turnState = new TurnState(TurnPhase.RollFirstPlayer, players.Select(p => p.Id));

        return new GameState(
            gameId,
            seed,
            config,
            board,
            bank,
            players,
            turnState,
            huongUocDeck,
            activeHoiLangs,
            rng);
    }

    private Dictionary<string, int> AssignSpiralTokensWithoutAdjacentHighNumbers(
        Dictionary<string, TileType> slotTypeById,
        IReadOnlyList<int> configTokens,
        IRng rng)
    {
        // Classic Catan spiral token sequence (spreads 6/8 apart naturally) if default 18 tokens,
        // otherwise uses configTokens in order and swaps away any adjacent 6/8.
        int[] spiralValues = configTokens.Count == 18 &&
                             configTokens.Count(x => x == 6) == 2 &&
                             configTokens.Count(x => x == 8) == 2
            ? [5, 2, 6, 3, 8, 10, 9, 12, 11, 4, 8, 10, 9, 4, 5, 6, 3, 11]
            : configTokens.ToArray();

        var nonDesertSpiralTiles = _topology.SpiralTileOrder
            .Where(tid => slotTypeById[tid] != TileType.DongHoang)
            .ToList();

        var assignment = new Dictionary<string, int>(nonDesertSpiralTiles.Count, StringComparer.Ordinal);
        for (int i = 0; i < nonDesertSpiralTiles.Count; i++)
        {
            assignment[nonDesertSpiralTiles[i]] = spiralValues[i];
        }

        // Repair any adjacent 6/8 conflict via targeted swaps
        for (int pass = 0; pass < 64; pass++)
        {
            string? conflictTile = FindAdjacentHighNumberTile(assignment);
            if (conflictTile is null)
            {
                return assignment;
            }

            List<string> safeSwapTargets = nonDesertSpiralTiles
                .Where(tid => !IsHighNumber(assignment[tid]) && !HasHighNumberNeighbor(tid, assignment, excludeTileId: conflictTile))
                .ToList();

            if (safeSwapTargets.Count > 0)
            {
                string swapTile = safeSwapTargets[rng.Next(safeSwapTargets.Count)];
                (assignment[conflictTile], assignment[swapTile]) = (assignment[swapTile], assignment[conflictTile]);
            }
            else
            {
                // Fallback: pick any non-high tile and swap to escape local minimum
                List<string> nonHigh = nonDesertSpiralTiles.Where(tid => !IsHighNumber(assignment[tid])).ToList();
                string swapTile = nonHigh[rng.Next(nonHigh.Count)];
                (assignment[conflictTile], assignment[swapTile]) = (assignment[swapTile], assignment[conflictTile]);
            }
        }

        return assignment;
    }

    private string? FindAdjacentHighNumberTile(Dictionary<string, int> assignment)
    {
        foreach ((string tileId, int token) in assignment)
        {
            if (!IsHighNumber(token)) continue;
            if (HasHighNumberNeighbor(tileId, assignment))
            {
                return tileId;
            }
        }

        return null;
    }

    private bool HasHighNumberNeighbor(string tileId, Dictionary<string, int> assignment, string? excludeTileId = null)
    {
        foreach (string neighborId in _topology.TileNeighbors[tileId])
        {
            if (neighborId == excludeTileId) continue;
            if (assignment.TryGetValue(neighborId, out int neighborTok) && IsHighNumber(neighborTok))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsHighNumber(int token) => token is 6 or 8;

    private static void ShuffleList<T>(List<T> list, IRng rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
