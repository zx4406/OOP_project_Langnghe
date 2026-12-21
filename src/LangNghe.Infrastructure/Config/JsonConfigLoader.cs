using System.Text.Json;
using System.Text.Json.Serialization;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Infrastructure.Config;

/// <summary>
/// Loads and validates external JSON rule configurations from relative paths (GDD Section 16.3 &amp; 16.4).
/// Throws ConfigInvalidException on missing files, malformed JSON, missing fields, or invalid rule bounds.
/// </summary>
public sealed class JsonConfigLoader
{
    public const string DefaultRelativeConfigPath = "config/default-rules.v1.json";
    public const string FastGameRelativeConfigPath = "config/variants/fast-game.v1.json";
    public const string LongGameRelativeConfigPath = "config/variants/long-game.v1.json";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public GameConfig LoadDefault(string? baseDirectory = null)
    {
        string resolved = ResolveRelativePath(DefaultRelativeConfigPath, baseDirectory);
        return LoadFromFile(resolved);
    }

    public GameConfig LoadFastGame(string? baseDirectory = null)
    {
        string resolved = ResolveRelativePath(FastGameRelativeConfigPath, baseDirectory);
        return LoadFromFile(resolved);
    }

    public GameConfig LoadLongGame(string? baseDirectory = null)
    {
        string resolved = ResolveRelativePath(LongGameRelativeConfigPath, baseDirectory);
        return LoadFromFile(resolved);
    }

    public IReadOnlyDictionary<string, GameConfig> LoadVariants(string? baseDirectory = null) =>
        new Dictionary<string, GameConfig>(StringComparer.OrdinalIgnoreCase)
        {
            ["default"] = LoadDefault(baseDirectory),
            ["fast"] = LoadFastGame(baseDirectory),
            ["long"] = LoadLongGame(baseDirectory)
        };

    public GameConfig LoadFromFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ConfigInvalidException("Config file path cannot be empty.");
        }

        string resolvedPath = File.Exists(path)
            ? path
            : TryResolveFromWorkingOrAppBase(path) ?? path;

        if (!File.Exists(resolvedPath))
        {
            throw new ConfigInvalidException($"Config file not found: '{path}'.");
        }

        string json;
        try
        {
            json = File.ReadAllText(resolvedPath);
        }
        catch (IOException ex)
        {
            throw new ConfigInvalidException($"Failed to read config file '{resolvedPath}': {ex.Message}", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new ConfigInvalidException($"Access denied reading config file '{resolvedPath}': {ex.Message}", ex);
        }

        return LoadFromJson(json);
    }

    public GameConfig LoadFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new ConfigInvalidException("Config JSON payload is empty.");
        }

        RawGameConfigDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<RawGameConfigDto>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new ConfigInvalidException($"Malformed config JSON: {ex.Message}", ex);
        }

        if (dto is null)
        {
            throw new ConfigInvalidException("Config JSON deserialized to null.");
        }

        GameConfig config = MapAndValidateDto(dto);
        config.Validate();
        return config;
    }

    public static string ResolveRelativePath(string relativePath, string? startDirectory = null)
    {
        if (Path.IsPathRooted(relativePath))
        {
            return relativePath;
        }

        string? found = TryResolveFromWorkingOrAppBase(relativePath, startDirectory);
        if (found is not null)
        {
            return found;
        }

        throw new ConfigInvalidException($"Could not locate relative config file '{relativePath}'.");
    }

    private static string? TryResolveFromWorkingOrAppBase(string relativePath, string? startDirectory = null)
    {
        string[] roots = startDirectory is not null
            ? [startDirectory, Directory.GetCurrentDirectory(), AppContext.BaseDirectory]
            : [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];

        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var dir = new DirectoryInfo(root);
            for (int depth = 0; depth < 8 && dir is not null; depth++)
            {
                string candidate = Path.Combine(dir.FullName, relativePath);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                dir = dir.Parent;
            }
        }

        return null;
    }

    private static GameConfig MapAndValidateDto(RawGameConfigDto dto)
    {
        if (dto.Timers is null)
            throw new ConfigInvalidException("Missing 'timers' section in config JSON.");
        if (dto.TileCounts is null)
            throw new ConfigInvalidException("Missing 'tileCounts' section in config JSON.");
        if (dto.NumberTokens is null)
            throw new ConfigInvalidException("Missing 'numberTokens' section in config JSON.");
        if (dto.BankRawSupply is null)
            throw new ConfigInvalidException("Missing 'bankRawSupply' section in config JSON.");
        if (dto.BankGoodsSupply is null)
            throw new ConfigInvalidException("Missing 'bankGoodsSupply' section in config JSON.");
        if (dto.HuongUocDeckCounts is null)
            throw new ConfigInvalidException("Missing 'huongUocDeckCounts' section in config JSON.");
        if (dto.PlayerStock is null)
            throw new ConfigInvalidException("Missing 'playerStock' section in config JSON.");
        if (dto.Costs is null)
            throw new ConfigInvalidException("Missing 'costs' section in config JSON.");
        if (dto.DiceProbabilities is null || dto.DiceProbabilities.Count == 0)
            throw new ConfigInvalidException("Missing 'diceProbabilities' section in config JSON.");

        var diceProbs = new Dictionary<int, int>();
        foreach ((string key, int pips) in dto.DiceProbabilities)
        {
            if (!int.TryParse(key, out int roll) || roll < 2 || roll > 12 || pips <= 0)
            {
                throw new ConfigInvalidException($"Invalid diceProbabilities entry '{key}': {pips}.");
            }

            diceProbs[roll] = pips;
        }

        CostTable costs = new(
            Road: RequireCost(dto.Costs.Road, "costs.road"),
            Boat: RequireCost(dto.Costs.Boat, "costs.boat"),
            BoatWithBenThuyen: RequireCost(dto.Costs.BoatWithBenThuyen, "costs.boatWithBenThuyen"),
            Nha: RequireCost(dto.Costs.Nha, "costs.nha"),
            Dinh: RequireCost(dto.Costs.Dinh, "costs.dinh"),
            XuongNghe: RequireCost(dto.Costs.XuongNghe, "costs.xuongNghe"),
            XuongNgheThoCa: RequireCost(dto.Costs.XuongNgheThoCa, "costs.xuongNgheThoCa"),
            Dike: RequireCost(dto.Costs.Dike, "costs.dike"),
            HuongUoc: RequireCost(dto.Costs.HuongUoc, "costs.huongUoc"));

        return new GameConfig(
            ConfigName: dto.ConfigName ?? string.Empty,
            ConfigVersion: dto.ConfigVersion ?? string.Empty,
            VictoryPointsToWin: dto.VictoryPointsToWin,
            MinPlayers: dto.MinPlayers,
            MaxPlayers: dto.MaxPlayers,
            HoiLangCountPerGame: dto.HoiLangCountPerGame,
            ChoPhienIntervalRounds: dto.ChoPhienIntervalRounds,
            ChoPhienMarketTradesPerPlayer: dto.ChoPhienMarketTradesPerPlayer,
            ChoPhienMarketRatio: dto.ChoPhienMarketRatio,
            ChoPhienFreeTradeSeconds: dto.ChoPhienFreeTradeSeconds,
            DefaultMarketRatio: dto.DefaultMarketRatio,
            ReducedMarketRatio: dto.ReducedMarketRatio,
            GoodsBuildValue: dto.GoodsBuildValue,
            GoodsMarketValue: dto.GoodsMarketValue,
            GoodsPerVictoryPoint: dto.GoodsPerVictoryPoint,
            MaxGoodsVictoryPoints: dto.MaxGoodsVictoryPoints,
            DefaultHandDiscardLimit: dto.DefaultHandDiscardLimit,
            KhoThocHandDiscardLimit: dto.KhoThocHandDiscardLimit,
            MissedTurnsToAbandon: dto.MissedTurnsToAbandon,
            MinLongestChainForHoiLang: dto.MinLongestChainForHoiLang,
            MinTuanPhuForHoiLang: dto.MinTuanPhuForHoiLang,
            MinRiverEdges: dto.MinRiverEdges,
            MaxRiverEdges: dto.MaxRiverEdges,
            Timers: new TimerConfig(
                dto.Timers.TradeSeconds,
                dto.Timers.BuildSeconds,
                dto.Timers.DiscardSeconds),
            TileCounts: dto.TileCounts,
            NumberTokens: dto.NumberTokens,
            BankRawSupply: dto.BankRawSupply,
            BankGoodsSupply: dto.BankGoodsSupply,
            HuongUocDeckCounts: dto.HuongUocDeckCounts,
            PlayerStock: new PlayerStockConfig(
                dto.PlayerStock.Roads,
                dto.PlayerStock.Boats,
                dto.PlayerStock.Nhas,
                dto.PlayerStock.Dinhs,
                dto.PlayerStock.XuongNghes,
                dto.PlayerStock.Dikes),
            Costs: costs,
            DiceProbabilities: diceProbs);
    }

    private static IReadOnlyDictionary<ResourceType, int> RequireCost(
        Dictionary<ResourceType, int>? cost,
        string fieldName)
    {
        if (cost is null || cost.Count == 0 || cost.Values.Any(v => v < 0))
        {
            throw new ConfigInvalidException($"Invalid or missing cost table '{fieldName}'.");
        }

        return cost;
    }

    private sealed class RawGameConfigDto
    {
        public string? ConfigName { get; set; }
        public string? ConfigVersion { get; set; }
        public int VictoryPointsToWin { get; set; }
        public int MinPlayers { get; set; }
        public int MaxPlayers { get; set; }
        public int HoiLangCountPerGame { get; set; }
        public int ChoPhienIntervalRounds { get; set; }
        public int ChoPhienMarketTradesPerPlayer { get; set; }
        public int ChoPhienMarketRatio { get; set; }
        public int ChoPhienFreeTradeSeconds { get; set; }
        public int DefaultMarketRatio { get; set; }
        public int ReducedMarketRatio { get; set; }
        public int GoodsBuildValue { get; set; }
        public int GoodsMarketValue { get; set; }
        public int GoodsPerVictoryPoint { get; set; }
        public int MaxGoodsVictoryPoints { get; set; }
        public int DefaultHandDiscardLimit { get; set; }
        public int KhoThocHandDiscardLimit { get; set; }
        public int MissedTurnsToAbandon { get; set; }
        public int MinLongestChainForHoiLang { get; set; }
        public int MinTuanPhuForHoiLang { get; set; }
        public int MinRiverEdges { get; set; }
        public int MaxRiverEdges { get; set; }
        public RawTimerDto? Timers { get; set; }
        public Dictionary<TileType, int>? TileCounts { get; set; }
        public List<int>? NumberTokens { get; set; }
        public Dictionary<ResourceType, int>? BankRawSupply { get; set; }
        public Dictionary<GoodsType, int>? BankGoodsSupply { get; set; }
        public Dictionary<HuongUocType, int>? HuongUocDeckCounts { get; set; }
        public RawStockDto? PlayerStock { get; set; }
        public RawCostsDto? Costs { get; set; }
        public Dictionary<string, int>? DiceProbabilities { get; set; }
    }

    private sealed class RawTimerDto
    {
        public int TradeSeconds { get; set; }
        public int BuildSeconds { get; set; }
        public int DiscardSeconds { get; set; }
    }

    private sealed class RawStockDto
    {
        public int Roads { get; set; }
        public int Boats { get; set; }
        public int Nhas { get; set; }
        public int Dinhs { get; set; }
        public int XuongNghes { get; set; }
        public int Dikes { get; set; }
    }

    private sealed class RawCostsDto
    {
        public Dictionary<ResourceType, int>? Road { get; set; }
        public Dictionary<ResourceType, int>? Boat { get; set; }
        public Dictionary<ResourceType, int>? BoatWithBenThuyen { get; set; }
        public Dictionary<ResourceType, int>? Nha { get; set; }
        public Dictionary<ResourceType, int>? Dinh { get; set; }
        public Dictionary<ResourceType, int>? XuongNghe { get; set; }
        public Dictionary<ResourceType, int>? XuongNgheThoCa { get; set; }
        public Dictionary<ResourceType, int>? Dike { get; set; }
        public Dictionary<ResourceType, int>? HuongUoc { get; set; }
    }
}
