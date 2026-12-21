using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LangNghe.Core.Cards;
using LangNghe.Core.Cards.HoiLang;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Clans;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Messages;

namespace LangNghe.Infrastructure.Persistence;

/// <summary>
/// Serializes and deserializes GameRecord, GameAction, and full GameState snapshots
/// inside a SHA-256 checksummed JSON envelope. Throws SaveCorruptedException on any
/// malformed JSON, missing required field, unknown type, or checksum mismatch (ZERO empty catch).
/// </summary>
public sealed class GameSaveSerializer
{
    public const int CurrentFormatVersion = 1;

    private static readonly Dictionary<string, Type> ActionTypeByName = new(StringComparer.Ordinal)
    {
        [nameof(RollFirstPlayerAction)] = typeof(RollFirstPlayerAction),
        [nameof(SetupPlaceNhaAction)] = typeof(SetupPlaceNhaAction),
        [nameof(SetupPlaceRoadAction)] = typeof(SetupPlaceRoadAction),
        [nameof(RollDiceAction)] = typeof(RollDiceAction),
        [nameof(DiscardCardsAction)] = typeof(DiscardCardsAction),
        [nameof(MoveNuocLonAction)] = typeof(MoveNuocLonAction),
        [nameof(ProposeTradeAction)] = typeof(ProposeTradeAction),
        [nameof(RespondTradeAction)] = typeof(RespondTradeAction),
        [nameof(BankTradeAction)] = typeof(BankTradeAction),
        [nameof(LuxuryTradeAction)] = typeof(LuxuryTradeAction),
        [nameof(ChoPhienMarketTradeAction)] = typeof(ChoPhienMarketTradeAction),
        [nameof(EndChoPhienFreeTradeAction)] = typeof(EndChoPhienFreeTradeAction),
        [nameof(BuildRoadAction)] = typeof(BuildRoadAction),
        [nameof(BuildBoatAction)] = typeof(BuildBoatAction),
        [nameof(BuildNhaAction)] = typeof(BuildNhaAction),
        [nameof(UpgradeDinhAction)] = typeof(UpgradeDinhAction),
        [nameof(AttachXuongNgheAction)] = typeof(AttachXuongNgheAction),
        [nameof(CraftGoodsAction)] = typeof(CraftGoodsAction),
        [nameof(BuildDikeAction)] = typeof(BuildDikeAction),
        [nameof(BuyHuongUocAction)] = typeof(BuyHuongUocAction),
        [nameof(PlayHuongUocAction)] = typeof(PlayHuongUocAction),
        [nameof(EndPhaseAction)] = typeof(EndPhaseAction),
        [nameof(SetAwayAction)] = typeof(SetAwayAction),
        [nameof(AbandonAction)] = typeof(AbandonAction),
        [nameof(TimeoutAction)] = typeof(TimeoutAction)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };

    public string SerializeRecord(GameRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ValidateRecord(record);

        string payloadJson = JsonSerializer.Serialize(record, JsonOptions);
        string checksum = ComputeSha256Hex(payloadJson);
        var envelope = new SaveEnvelope(CurrentFormatVersion, payloadJson, checksum);
        return JsonSerializer.Serialize(envelope, JsonOptions);
    }

    public GameRecord DeserializeRecord(string envelopeJson)
    {
        string payloadJson = UnwrapAndVerifyEnvelope(envelopeJson);

        GameRecord? record;
        try
        {
            record = JsonSerializer.Deserialize<GameRecord>(payloadJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new SaveCorruptedException($"Failed to parse GameRecord payload: {ex.Message}", ex);
        }

        if (record is null)
        {
            throw new SaveCorruptedException("Deserialized GameRecord is null.");
        }

        ValidateRecord(record);
        return record;
    }

    public SerializedActionEntry SerializeAction(int index, GameAction action, DateTimeOffset? timestampUtc = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        Type type = action.GetType();
        string payloadJson = JsonSerializer.Serialize(action, type, JsonOptions);
        return new SerializedActionEntry(
            Index: index,
            ActionType: type.Name,
            PlayerId: action.PlayerId,
            PayloadJson: payloadJson,
            TimestampUtc: timestampUtc ?? DateTimeOffset.UtcNow);
    }

    public GameAction DeserializeAction(SerializedActionEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (string.IsNullOrWhiteSpace(entry.ActionType) ||
            !ActionTypeByName.TryGetValue(entry.ActionType, out Type? targetType))
        {
            throw new SaveCorruptedException($"Unknown or missing GameAction type '{entry.ActionType}'.");
        }

        if (string.IsNullOrWhiteSpace(entry.PayloadJson))
        {
            throw new SaveCorruptedException($"Missing PayloadJson for action '{entry.ActionType}' at index {entry.Index}.");
        }

        try
        {
            object? obj = JsonSerializer.Deserialize(entry.PayloadJson, targetType, JsonOptions);
            if (obj is not GameAction action)
            {
                throw new SaveCorruptedException($"Action payload at index {entry.Index} did not deserialize to GameAction.");
            }

            return action;
        }
        catch (JsonException ex)
        {
            throw new SaveCorruptedException($"Corrupted GameAction JSON at index {entry.Index}: {ex.Message}", ex);
        }
    }

    public string SerializeGameState(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        (ulong rngS0, ulong rngS1) = ExtractRngState(state.Rng, state.Seed);

        var snapshot = new GameStateSnapshotDto
        {
            GameId = state.GameId,
            Seed = state.Seed,
            Config = state.Config,
            WinnerId = state.WinnerId,
            EventSequence = state.EventSequence,
            NextCardInstanceSeq = state.NextCardInstanceSeq,
            NextTradeOfferSeq = state.NextTradeOfferSeq,
            RngState0 = rngS0,
            RngState1 = rngS1,
            NuocLonTileId = state.Board.NuocLonTileId,
            RiverEdgeIds = state.Board.RiverEdgeIds.ToList(),
            Tiles = state.Board.Tiles.Values
                .OrderBy(t => t.TileId, StringComparer.Ordinal)
                .Select(t => new TileSnapshotDto(t.TileId, t.Coord.Q, t.Coord.R, t.TileType, t.NumberToken))
                .ToList(),
            Buildings = state.Board.Buildings.Values
                .OrderBy(b => b.VertexId, StringComparer.Ordinal)
                .Select(b => new BuildingSnapshotDto(b.VertexId, b.OwnerId, b.BuildingKind, b.Benefit, b.HasXuongNghe, b.XuongNgheUsedThisTurn))
                .ToList(),
            PathPieces = state.Board.PathPieces.Values
                .OrderBy(p => p.EdgeId, StringComparer.Ordinal)
                .Select(p => new PathPieceSnapshotDto(p.EdgeId, p.OwnerId, p.PieceKind))
                .ToList(),
            Dikes = new Dictionary<string, string>(state.Board.DikeOwners, StringComparer.Ordinal),
            BankRaw = new Dictionary<ResourceType, int>(state.Bank.RawSupply),
            BankGoods = new Dictionary<GoodsType, int>(state.Bank.GoodsSupply),
            DeckCardKeys = state.HuongUocDeck.Cards.Select(c => c.CardKey).ToList(),
            ActiveHoiLangs = state.ActiveHoiLangs
                .Select(s => new HoiLangSnapshotDto(s.Card.Type, s.HolderPlayerId, s.HolderMetric))
                .ToList(),
            TurnState = new TurnStateSnapshotDto(
                state.TurnState.Phase,
                state.TurnState.Round,
                state.TurnState.TurnNumber,
                state.TurnState.CurrentPlayerIndex,
                state.TurnState.SetupStepIndex,
                state.TurnState.ExpectingSetupRoad,
                state.TurnState.PendingSetupAnchorVertexId,
                state.TurnState.LastDice?.Die1,
                state.TurnState.LastDice?.Die2,
                state.TurnState.PendingPlayers.ToList(),
                state.TurnState.ChoPhienMarketPlayerIndex,
                state.TurnState.RoundsCompletedSinceChoPhien,
                state.TurnState.TurnsCompletedInCurrentRound,
                state.TurnState.NextTurnPlayerIndexAfterChoPhien,
                state.TurnState.CompletedPlayers.ToList(),
                new Dictionary<string, int>(state.TurnState.FirstPlayerRolls, StringComparer.Ordinal),
                state.TurnState.FirstPlayerContenders.ToList()),
            Players = state.Players.Select(p => new PlayerSnapshotDto(
                p.Id,
                p.Name,
                p.Color,
                p.Clan.Id,
                p.IsBot,
                p.Presence,
                p.MissedTurns,
                p.TuanPhuPlayed,
                p.TotalMamCrafted,
                p.TotalDikesBuilt,
                p.MaxSingleRollProduction,
                p.HuongUocPlayedThisTurn,
                p.ChoPhienMarketTradesUsed,
                new Dictionary<PieceStockType, int>(p.Stock),
                new Dictionary<ResourceType, int>(p.Hand.GetRawSnapshot()),
                p.Hand.CaFresh,
                p.Hand.CaSpoiling,
                new Dictionary<GoodsType, int>(p.Hand.Goods),
                p.Hand.HuongUocCards.Select(c => new HuongUocEntrySnapshotDto(
                    c.InstanceId, c.Card.CardKey, c.DrawnOnTurnNumber, c.IsRevealed)).ToList())).ToList(),
            TradeOffers = state.TradeOffers.Select(o => new TradeOfferSnapshotDto(
                o.Id, o.FromPlayerId, o.ToPlayerId,
                new Dictionary<ResourceType, int>(o.GiveRaw),
                new Dictionary<GoodsType, int>(o.GiveGoods),
                new Dictionary<ResourceType, int>(o.WantRaw),
                new Dictionary<GoodsType, int>(o.WantGoods),
                o.CreatedOnTurn,
                o.Status,
                o.DeclinedByPlayerIds.ToList())).ToList()
        };

        string payloadJson = JsonSerializer.Serialize(snapshot, JsonOptions);
        string checksum = ComputeSha256Hex(payloadJson);
        return JsonSerializer.Serialize(new SaveEnvelope(CurrentFormatVersion, payloadJson, checksum), JsonOptions);
    }

    public GameState DeserializeGameState(string envelopeJson, HuongUocFactory? huongUocFactory = null)
    {
        string payloadJson = UnwrapAndVerifyEnvelope(envelopeJson);
        HuongUocFactory factory = huongUocFactory ?? HuongUocFactory.CreateDefault();

        GameStateSnapshotDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<GameStateSnapshotDto>(payloadJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new SaveCorruptedException($"Failed to parse GameState snapshot payload: {ex.Message}", ex);
        }

        if (dto is null ||
            string.IsNullOrWhiteSpace(dto.GameId) ||
            dto.Config is null ||
            dto.Tiles is null || dto.Tiles.Count != 19 ||
            dto.Players is null || dto.Players.Count < 2 ||
            dto.TurnState is null)
        {
            throw new SaveCorruptedException("GameState snapshot is missing required structural fields.");
        }

        try
        {
            dto.Config.Validate();

            var tiles = dto.Tiles.Select(t => new Tile(t.TileId, new AxialCoord(t.Q, t.R), t.TileType, t.NumberToken)).ToList();
            var board = new Board(BoardTopology.Standard, tiles, dto.RiverEdgeIds ?? [], dto.NuocLonTileId);

            foreach (BuildingSnapshotDto b in dto.Buildings ?? [])
            {
                Building building = b.BuildingKind == "Dinh" && b.Benefit.HasValue
                    ? new Dinh(b.VertexId, b.OwnerId, b.Benefit.Value, b.HasXuongNghe, b.XuongNgheUsedThisTurn)
                    : new Nha(b.VertexId, b.OwnerId, b.HasXuongNghe, b.XuongNgheUsedThisTurn);
                board.RestoreBuilding(building);
            }

            foreach (PathPieceSnapshotDto p in dto.PathPieces ?? [])
            {
                PathPiece piece = (p.PieceKind == "Boat" || board.IsRiverEdge(p.EdgeId))
                    ? new Boat(p.EdgeId, p.OwnerId)
                    : new Road(p.EdgeId, p.OwnerId);
                board.RestorePathPiece(piece);
            }

            foreach ((string tileId, string ownerId) in dto.Dikes ?? new Dictionary<string, string>())
            {
                board.RestoreDike(tileId, ownerId);
            }

            Bank bank = Bank.Restore(
                dto.BankRaw ?? new Dictionary<ResourceType, int>(),
                dto.BankGoods ?? new Dictionary<GoodsType, int>(),
                dto.Config.BankRawSupply,
                dto.Config.BankGoodsSupply);

            var players = new List<Player>(dto.Players.Count);
            foreach (PlayerSnapshotDto p in dto.Players)
            {
                var player = new Player(p.Id, p.Name, p.Color, Clan.FromId(p.ClanId), dto.Config.PlayerStock, p.IsBot);

                foreach (PieceStockType st in Enum.GetValues<PieceStockType>())
                {
                    int init = dto.Config.PlayerStock.GetInitialCount(st);
                    int target = p.Stock.GetValueOrDefault(st, init);
                    int diff = Math.Max(0, init - target);
                    for (int i = 0; i < diff; i++) player.ConsumeStock(st);
                }

                player.RestoreState(
                    p.Presence,
                    p.MissedTurns,
                    p.TuanPhuPlayed,
                    p.TotalMamCrafted,
                    p.TotalDikesBuilt,
                    p.MaxSingleRollProduction,
                    p.HuongUocPlayedThisTurn,
                    p.ChoPhienMarketTradesUsed);

                foreach (ResourceType res in Enum.GetValues<ResourceType>())
                {
                    if (res == ResourceType.Ca) continue;
                    int qty = p.Raw.GetValueOrDefault(res, 0);
                    if (qty > 0) player.Hand.AddRaw(res, qty);
                }

                if (p.CaSpoiling > 0)
                {
                    player.Hand.AddRaw(ResourceType.Ca, p.CaSpoiling);
                    player.Hand.RotateAndSpoilFish(isImmuneToSpoilage: false);
                }

                if (p.CaFresh > 0)
                {
                    player.Hand.AddRaw(ResourceType.Ca, p.CaFresh);
                }

                foreach ((GoodsType g, int qty) in p.Goods)
                {
                    if (qty > 0) player.Hand.AddGoods(g, qty);
                }

                foreach (HuongUocEntrySnapshotDto cardEntry in p.HuongUocCards)
                {
                    HuongUocCard card = factory.Create(cardEntry.CardKey);
                    player.Hand.AddHuongUoc(new HuongUocHandEntry(cardEntry.InstanceId, card, cardEntry.DrawnOnTurnNumber, cardEntry.IsRevealed));
                }

                players.Add(player);
            }

            var deckCards = (dto.DeckCardKeys ?? []).Select(factory.Create).ToList();
            var deck = new Deck<HuongUocCard>(deckCards);

            var hoiLangs = (dto.ActiveHoiLangs ?? [])
                .Select(h => new HoiLangSlot(HoiLangCard.FromType(h.Type), h.HolderPlayerId, h.HolderMetric))
                .ToList();

            TurnState turnState = RestoreTurnState(dto.TurnState, players.Select(p => p.Id));
            IRng rng = (dto.RngState0 != 0UL || dto.RngState1 != 0UL)
                ? DeterministicRng.FromState(dto.RngState0, dto.RngState1)
                : new DeterministicRng(dto.Seed);

            var state = new GameState(dto.GameId, dto.Seed, dto.Config, board, bank, players, turnState, deck, hoiLangs, rng);

            int inferredCardSeq = players
                .SelectMany(p => p.Hand.HuongUocCards)
                .Select(c => ParseTrailingSequence(c.InstanceId))
                .DefaultIfEmpty(0)
                .Max();
            int inferredTradeSeq = (dto.TradeOffers ?? [])
                .Select(o => ParseTrailingSequence(o.Id))
                .DefaultIfEmpty(0)
                .Max();
            state.RestoreSequences(
                dto.EventSequence,
                Math.Max(dto.NextCardInstanceSeq, inferredCardSeq),
                Math.Max(dto.NextTradeOfferSeq, inferredTradeSeq));

            foreach (TradeOfferSnapshotDto o in dto.TradeOffers ?? [])
            {
                state.AddTradeOffer(new TradeOffer(
                    o.Id,
                    o.FromPlayerId,
                    o.ToPlayerId,
                    o.GiveRaw,
                    o.GiveGoods,
                    o.WantRaw,
                    o.WantGoods,
                    o.CreatedOnTurn,
                    o.Status,
                    o.DeclinedByPlayerIds));
            }

            if (!string.IsNullOrWhiteSpace(dto.WinnerId))
            {
                state.SetWinner(dto.WinnerId);
            }

            return state;
        }
        catch (GameException ex)
        {
            throw new SaveCorruptedException($"Snapshot failed domain reconstruction: {ex.Message}", ex);
        }
        catch (ArgumentException ex)
        {
            throw new SaveCorruptedException($"Snapshot contained invalid domain argument: {ex.Message}", ex);
        }
    }

    private static TurnState RestoreTurnState(TurnStateSnapshotDto snap, IEnumerable<string> playerIds)
    {
        var ts = new TurnState(TurnPhase.RollFirstPlayer, playerIds);
        (int Die1, int Die2)? lastDice = snap.LastDie1.HasValue && snap.LastDie2.HasValue
            ? (snap.LastDie1.Value, snap.LastDie2.Value)
            : null;

        ts.RestoreState(
            phase: snap.Phase,
            round: snap.Round,
            turnNumber: snap.TurnNumber,
            currentPlayerIndex: snap.CurrentPlayerIndex,
            setupStepIndex: snap.SetupStepIndex,
            expectingSetupRoad: snap.ExpectingSetupRoad,
            pendingSetupAnchorVertexId: snap.PendingSetupAnchorVertexId,
            lastDice: lastDice,
            choPhienMarketPlayerIndex: snap.ChoPhienMarketPlayerIndex,
            roundsCompletedSinceChoPhien: snap.RoundsCompletedSinceChoPhien,
            turnsCompletedInCurrentRound: snap.TurnsCompletedInCurrentRound,
            nextTurnPlayerIndexAfterChoPhien: snap.NextTurnPlayerIndexAfterChoPhien,
            pendingPlayers: snap.PendingPlayers ?? [],
            completedPlayers: snap.CompletedPlayers,
            firstPlayerRolls: snap.FirstPlayerRolls,
            firstPlayerContenders: snap.FirstPlayerContenders);

        return ts;
    }

    private static int ParseTrailingSequence(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return 0;
        int sep = id.LastIndexOf('_');
        if (sep < 0 || sep + 1 >= id.Length) return 0;
        return int.TryParse(id[(sep + 1)..], out int val) && val > 0 ? val : 0;
    }

    private static (ulong S0, ulong S1) ExtractRngState(IRng rng, int seed)
    {
        if (rng is DeterministicRng det)
        {
            return (det.State0, det.State1);
        }

        var fallback = new DeterministicRng(seed);
        return (fallback.State0, fallback.State1);
    }

    private static string UnwrapAndVerifyEnvelope(string envelopeJson)
    {
        if (string.IsNullOrWhiteSpace(envelopeJson))
        {
            throw new SaveCorruptedException("Save data is empty.");
        }

        SaveEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<SaveEnvelope>(envelopeJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new SaveCorruptedException($"Save data is not valid JSON: {ex.Message}", ex);
        }

        if (envelope is null)
        {
            throw new SaveCorruptedException("Save envelope deserialized to null.");
        }

        if (envelope.FormatVersion <= 0 || envelope.FormatVersion > CurrentFormatVersion)
        {
            throw new SaveCorruptedException($"Unsupported save format version: {envelope.FormatVersion}.");
        }

        if (string.IsNullOrWhiteSpace(envelope.PayloadJson))
        {
            throw new SaveCorruptedException("Save envelope is missing PayloadJson.");
        }

        if (string.IsNullOrWhiteSpace(envelope.Sha256Checksum))
        {
            throw new SaveCorruptedException("Save envelope is missing Sha256Checksum.");
        }

        string actualChecksum = ComputeSha256Hex(envelope.PayloadJson);
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(actualChecksum),
                Encoding.UTF8.GetBytes(envelope.Sha256Checksum.Trim().ToLowerInvariant())))
        {
            throw new SaveCorruptedException("Save data checksum verification failed (tampered or corrupted file).");
        }

        return envelope.PayloadJson;
    }

    private static void ValidateRecord(GameRecord record)
    {
        if (string.IsNullOrWhiteSpace(record.GameId))
            throw new SaveCorruptedException("GameRecord.GameId is required.");
        if (string.IsNullOrWhiteSpace(record.ConfigName) || string.IsNullOrWhiteSpace(record.ConfigVersion))
            throw new SaveCorruptedException("GameRecord ConfigName and ConfigVersion are required.");
        if (record.PlayersSummary is null)
            throw new SaveCorruptedException("GameRecord.PlayersSummary is required.");
        if (record.ActionLog is null)
            throw new SaveCorruptedException("GameRecord.ActionLog is required.");
        if (record.EventLog is null)
            throw new SaveCorruptedException("GameRecord.EventLog is required.");
        if (record.DurationMinutes < 0)
            throw new SaveCorruptedException("GameRecord.DurationMinutes cannot be negative.");
    }

    private static string ComputeSha256Hex(string input)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private sealed record SaveEnvelope(int FormatVersion, string PayloadJson, string Sha256Checksum);

    private sealed class GameStateSnapshotDto
    {
        public string GameId { get; set; } = string.Empty;
        public int Seed { get; set; }
        public GameConfig? Config { get; set; }
        public string? WinnerId { get; set; }
        public long EventSequence { get; set; }
        public int NextCardInstanceSeq { get; set; }
        public int NextTradeOfferSeq { get; set; }
        public ulong RngState0 { get; set; }
        public ulong RngState1 { get; set; }
        public string NuocLonTileId { get; set; } = string.Empty;
        public List<string>? RiverEdgeIds { get; set; }
        public List<TileSnapshotDto>? Tiles { get; set; }
        public List<BuildingSnapshotDto>? Buildings { get; set; }
        public List<PathPieceSnapshotDto>? PathPieces { get; set; }
        public Dictionary<string, string>? Dikes { get; set; }
        public Dictionary<ResourceType, int>? BankRaw { get; set; }
        public Dictionary<GoodsType, int>? BankGoods { get; set; }
        public List<string>? DeckCardKeys { get; set; }
        public List<HoiLangSnapshotDto>? ActiveHoiLangs { get; set; }
        public TurnStateSnapshotDto? TurnState { get; set; }
        public List<PlayerSnapshotDto>? Players { get; set; }
        public List<TradeOfferSnapshotDto>? TradeOffers { get; set; }
    }

    private sealed record TileSnapshotDto(string TileId, int Q, int R, TileType TileType, int? NumberToken);
    private sealed record BuildingSnapshotDto(string VertexId, string OwnerId, string BuildingKind, DinhBenefit? Benefit, bool HasXuongNghe, bool XuongNgheUsedThisTurn);
    private sealed record PathPieceSnapshotDto(string EdgeId, string OwnerId, string PieceKind);
    private sealed record HoiLangSnapshotDto(HoiLangType Type, string? HolderPlayerId, int HolderMetric);
    private sealed record TurnStateSnapshotDto(
        TurnPhase Phase,
        int Round,
        int TurnNumber,
        int CurrentPlayerIndex,
        int SetupStepIndex,
        bool ExpectingSetupRoad,
        string? PendingSetupAnchorVertexId,
        int? LastDie1,
        int? LastDie2,
        List<string> PendingPlayers,
        int ChoPhienMarketPlayerIndex = 0,
        int RoundsCompletedSinceChoPhien = 0,
        int TurnsCompletedInCurrentRound = 0,
        int NextTurnPlayerIndexAfterChoPhien = 0,
        List<string>? CompletedPlayers = null,
        Dictionary<string, int>? FirstPlayerRolls = null,
        List<string>? FirstPlayerContenders = null);
    private sealed record HuongUocEntrySnapshotDto(string InstanceId, string CardKey, int DrawnOnTurnNumber, bool IsRevealed);
    private sealed record PlayerSnapshotDto(string Id, string Name, string Color, ClanId ClanId, bool IsBot, PlayerPresence Presence, int MissedTurns, int TuanPhuPlayed, int TotalMamCrafted, int TotalDikesBuilt, int MaxSingleRollProduction, bool HuongUocPlayedThisTurn, int ChoPhienMarketTradesUsed, Dictionary<PieceStockType, int> Stock, Dictionary<ResourceType, int> Raw, int CaFresh, int CaSpoiling, Dictionary<GoodsType, int> Goods, List<HuongUocEntrySnapshotDto> HuongUocCards);
    private sealed record TradeOfferSnapshotDto(string Id, string FromPlayerId, string? ToPlayerId, Dictionary<ResourceType, int> GiveRaw, Dictionary<GoodsType, int> GiveGoods, Dictionary<ResourceType, int> WantRaw, Dictionary<GoodsType, int> WantGoods, int CreatedOnTurn, TradeOfferStatus Status, List<string>? DeclinedByPlayerIds = null);
}
