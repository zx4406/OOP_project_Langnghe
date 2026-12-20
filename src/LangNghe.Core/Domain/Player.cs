using LangNghe.Core.Clans;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Core.Domain;

/// <summary>
/// Rich Domain Player owning piece stocks, Clan strategy, presence state,
/// progress counters for HoiLang achievements, and delegating cards to Hand.
/// </summary>
public sealed class Player
{
    private readonly Dictionary<PieceStockType, int> _stock;

    public string Id { get; }
    public string Name { get; }
    public string Color { get; }
    public Clan Clan { get; }
    public bool IsBot { get; }
    public Hand Hand { get; }

    public PlayerPresence Presence { get; private set; }
    public int MissedTurns { get; private set; }
    public int TuanPhuPlayed { get; private set; }
    public int TotalMamCrafted { get; private set; }
    public int TotalDikesBuilt { get; private set; }
    public int MaxSingleRollProduction { get; private set; }
    public bool HuongUocPlayedThisTurn { get; private set; }
    public int ChoPhienMarketTradesUsed { get; private set; }

    public IReadOnlyDictionary<PieceStockType, int> Stock => _stock;
    public bool IsAbandoned => Presence == PlayerPresence.Abandoned;
    public bool IsActiveForTurn => Presence is PlayerPresence.Active or PlayerPresence.BotTakeover;

    public Player(
        string id,
        string name,
        string color,
        Clan clan,
        PlayerStockConfig stockConfig,
        bool isBot = false)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Player Id is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Player Name is required.", nameof(name));

        Id = id;
        Name = name;
        Color = string.IsNullOrWhiteSpace(color) ? "#B8332A" : color;
        Clan = clan ?? throw new ArgumentNullException(nameof(clan));
        IsBot = isBot;
        Hand = new Hand();
        Presence = PlayerPresence.Active;

        _stock = new Dictionary<PieceStockType, int>
        {
            [PieceStockType.Road] = stockConfig.Roads,
            [PieceStockType.Boat] = stockConfig.Boats,
            [PieceStockType.Nha] = stockConfig.Nhas,
            [PieceStockType.Dinh] = stockConfig.Dinhs,
            [PieceStockType.XuongNghe] = stockConfig.XuongNghes,
            [PieceStockType.Dike] = stockConfig.Dikes
        };
    }

    private Player(Player source)
    {
        Id = source.Id;
        Name = source.Name;
        Color = source.Color;
        Clan = source.Clan;
        IsBot = source.IsBot;
        Hand = source.Hand.Clone();
        Presence = source.Presence;
        MissedTurns = source.MissedTurns;
        TuanPhuPlayed = source.TuanPhuPlayed;
        TotalMamCrafted = source.TotalMamCrafted;
        TotalDikesBuilt = source.TotalDikesBuilt;
        MaxSingleRollProduction = source.MaxSingleRollProduction;
        HuongUocPlayedThisTurn = source.HuongUocPlayedThisTurn;
        ChoPhienMarketTradesUsed = source.ChoPhienMarketTradesUsed;
        _stock = new Dictionary<PieceStockType, int>(source._stock);
    }

    public int GetStock(PieceStockType type) => _stock[type];

    public void ConsumeStock(PieceStockType type)
    {
        if (_stock[type] <= 0)
        {
            throw new InvalidMoveException(ErrorCode.InsufficientStock,
                $"Player {Id} has no remaining {type} stock.");
        }

        _stock[type]--;
    }

    public void ReturnNhaToStock()
    {
        _stock[PieceStockType.Nha]++;
    }

    public void PayRaw(ResourceType resource, int amount, Bank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        Hand.RemoveRaw(resource, amount);
        bank.ReturnRaw(resource, amount);
    }

    public void ReceiveRaw(ResourceType resource, int amount, Bank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        bank.DispenseRaw(resource, amount);
        Hand.AddRaw(resource, amount);
    }

    public void PayGoods(GoodsType goods, int amount, Bank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        Hand.RemoveGoods(goods, amount);
        bank.ReturnGoods(goods, amount);
    }

    public void ReceiveGoods(GoodsType goods, int amount, Bank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        bank.DispenseGoods(goods, amount);
        Hand.AddGoods(goods, amount);
    }

    public void PayBuildCost(
        IReadOnlyDictionary<ResourceType, int> rawCost,
        IReadOnlyDictionary<GoodsType, int>? luxurySubstitution,
        int goodsBuildValue,
        Bank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        if (!Hand.TryComputeBuildPayment(rawCost, luxurySubstitution, goodsBuildValue, out var rawToPay, out var goodsToPay))
        {
            throw new InvalidMoveException(ErrorCode.InsufficientResources,
                $"Player {Id} does not have enough resources/goods to pay build cost.");
        }

        foreach ((ResourceType res, int qty) in rawToPay)
        {
            PayRaw(res, qty, bank);
        }

        foreach ((GoodsType goods, int qty) in goodsToPay)
        {
            PayGoods(goods, qty, bank);
        }
    }

    public void ApplyPresence(PlayerPresence newPresence)
    {
        if (Presence == PlayerPresence.Abandoned && newPresence != PlayerPresence.Abandoned)
        {
            throw new InvalidMoveException(ErrorCode.PlayerAbandoned,
                $"Player {Id} has permanently abandoned the match.");
        }

        Presence = newPresence;
        if (newPresence == PlayerPresence.Active)
        {
            MissedTurns = 0;
        }
    }

    public bool RecordMissedTurn(int missedTurnsToAbandon)
    {
        if (Presence == PlayerPresence.Abandoned)
        {
            return false;
        }

        MissedTurns++;
        if (MissedTurns >= missedTurnsToAbandon)
        {
            Presence = PlayerPresence.Abandoned;
            return true;
        }

        if (Presence == PlayerPresence.Active)
        {
            Presence = PlayerPresence.TemporarilyAway;
        }

        return false;
    }

    public void ResetMissedTurns()
    {
        MissedTurns = 0;
    }

    public void RecordTuanPhuPlayed() => TuanPhuPlayed++;
    public void RecordMamCrafted() => TotalMamCrafted++;
    public void RecordDikeBuilt() => TotalDikesBuilt++;

    public void RecordSingleRollProduction(int cardsReceived)
    {
        if (cardsReceived > MaxSingleRollProduction)
        {
            MaxSingleRollProduction = cardsReceived;
        }
    }

    public void MarkHuongUocPlayedThisTurn() => HuongUocPlayedThisTurn = true;
    public void ResetTurnFlags() => HuongUocPlayedThisTurn = false;
    public void RecordChoPhienMarketTrade() => ChoPhienMarketTradesUsed++;
    public void ResetChoPhienMarketTrades() => ChoPhienMarketTradesUsed = 0;

    public void RestoreState(
        PlayerPresence presence,
        int missedTurns,
        int tuanPhuPlayed,
        int totalMamCrafted,
        int totalDikesBuilt,
        int maxSingleRollProduction,
        bool huongUocPlayedThisTurn,
        int choPhienMarketTradesUsed)
    {
        if (missedTurns < 0 || tuanPhuPlayed < 0 || totalMamCrafted < 0 ||
            totalDikesBuilt < 0 || maxSingleRollProduction < 0 || choPhienMarketTradesUsed < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(missedTurns), "Player progress counters cannot be negative.");
        }

        Presence = presence;
        MissedTurns = missedTurns;
        TuanPhuPlayed = tuanPhuPlayed;
        TotalMamCrafted = totalMamCrafted;
        TotalDikesBuilt = totalDikesBuilt;
        MaxSingleRollProduction = maxSingleRollProduction;
        HuongUocPlayedThisTurn = huongUocPlayedThisTurn;
        ChoPhienMarketTradesUsed = choPhienMarketTradesUsed;
    }

    public Player Clone() => new(this);
}
