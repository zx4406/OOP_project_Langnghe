using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Core.Domain;

public sealed class HuongUocHandEntry
{
    public string InstanceId { get; }
    public HuongUocCard Card { get; }
    public int DrawnOnTurnNumber { get; }
    public bool IsRevealed { get; private set; }

    public HuongUocHandEntry(string instanceId, HuongUocCard card, int drawnOnTurnNumber, bool isRevealed = false)
    {
        if (string.IsNullOrWhiteSpace(instanceId))
            throw new ArgumentException("InstanceId is required.", nameof(instanceId));

        InstanceId = instanceId;
        Card = card ?? throw new ArgumentNullException(nameof(card));
        DrawnOnTurnNumber = drawnOnTurnNumber;
        IsRevealed = isRevealed;
    }

    public void Reveal() => IsRevealed = true;

    public HuongUocHandEntry Clone() => new(InstanceId, (HuongUocCard)Card.Clone(), DrawnOnTurnNumber, IsRevealed);
}

/// <summary>
/// Rich Domain Hand owning all raw resources (including Fresh vs Spoiling Ca),
/// luxury goods, and private HuongUoc cards. Blocks any negative balance.
/// </summary>
public sealed class Hand
{
    private readonly Dictionary<ResourceType, int> _rawNonCa;
    private readonly Dictionary<GoodsType, int> _goods;
    private readonly List<HuongUocHandEntry> _huongUocCards;

    public int CaFresh { get; private set; }
    public int CaSpoiling { get; private set; }

    public IReadOnlyDictionary<GoodsType, int> Goods => _goods;
    public IReadOnlyList<HuongUocHandEntry> HuongUocCards => _huongUocCards;

    public Hand()
    {
        _rawNonCa = new Dictionary<ResourceType, int>
        {
            [ResourceType.Lua] = 0,
            [ResourceType.Tre] = 0,
            [ResourceType.Gom] = 0,
            [ResourceType.To] = 0
        };
        _goods = new Dictionary<GoodsType, int>
        {
            [GoodsType.LuaSilk] = 0,
            [GoodsType.GomMen] = 0,
            [GoodsType.Mam] = 0
        };
        _huongUocCards = [];
        CaFresh = 0;
        CaSpoiling = 0;
    }

    private Hand(Hand source)
    {
        _rawNonCa = new Dictionary<ResourceType, int>(source._rawNonCa);
        _goods = new Dictionary<GoodsType, int>(source._goods);
        _huongUocCards = source._huongUocCards.Select(e => e.Clone()).ToList();
        CaFresh = source.CaFresh;
        CaSpoiling = source.CaSpoiling;
    }

    public int GetRaw(ResourceType resource) =>
        resource == ResourceType.Ca ? CaFresh + CaSpoiling : _rawNonCa[resource];

    public int GetGoods(GoodsType goods) => _goods[goods];

    public IReadOnlyDictionary<ResourceType, int> GetRawSnapshot() => new Dictionary<ResourceType, int>
    {
        [ResourceType.Lua] = _rawNonCa[ResourceType.Lua],
        [ResourceType.Tre] = _rawNonCa[ResourceType.Tre],
        [ResourceType.Gom] = _rawNonCa[ResourceType.Gom],
        [ResourceType.To] = _rawNonCa[ResourceType.To],
        [ResourceType.Ca] = CaFresh + CaSpoiling
    };

    public void AddRaw(ResourceType resource, int amount)
    {
        if (amount < 0)
            throw new InvalidMoveException(ErrorCode.InvalidAction, "Cannot add negative raw resources.");
        if (amount == 0)
            return;

        if (resource == ResourceType.Ca)
        {
            // Newly acquired fish starts upright (fresh)
            CaFresh += amount;
        }
        else
        {
            _rawNonCa[resource] += amount;
        }
    }

    public void RemoveRaw(ResourceType resource, int amount)
    {
        if (amount < 0)
            throw new InvalidMoveException(ErrorCode.InvalidAction, "Cannot remove negative raw resources.");
        if (amount == 0)
            return;

        if (resource == ResourceType.Ca)
        {
            int totalCa = CaFresh + CaSpoiling;
            if (totalCa < amount)
            {
                throw new InvalidMoveException(ErrorCode.InsufficientResources,
                    $"Insufficient Ca: have {totalCa}, need {amount}.");
            }

            // Spend spoiling (horizontal) fish first, then fresh (upright) fish
            int fromSpoiling = Math.Min(CaSpoiling, amount);
            CaSpoiling -= fromSpoiling;
            CaFresh -= amount - fromSpoiling;
        }
        else
        {
            if (_rawNonCa[resource] < amount)
            {
                throw new InvalidMoveException(ErrorCode.InsufficientResources,
                    $"Insufficient {resource}: have {_rawNonCa[resource]}, need {amount}.");
            }

            _rawNonCa[resource] -= amount;
        }
    }

    public void AddGoods(GoodsType goods, int amount)
    {
        if (amount < 0)
            throw new InvalidMoveException(ErrorCode.InvalidAction, "Cannot add negative luxury goods.");
        if (amount == 0)
            return;

        _goods[goods] += amount;
    }

    public void RemoveGoods(GoodsType goods, int amount)
    {
        if (amount < 0)
            throw new InvalidMoveException(ErrorCode.InvalidAction, "Cannot remove negative luxury goods.");
        if (amount == 0)
            return;

        if (_goods[goods] < amount)
        {
            throw new InvalidMoveException(ErrorCode.InsufficientResources,
                $"Insufficient {goods}: have {_goods[goods]}, need {amount}.");
        }

        _goods[goods] -= amount;
    }

    /// <summary>
    /// End-of-turn fresh/spoiling fish lifecycle (GDD Section 4).
    /// Returns the number of spoiled Ca cards that must be returned to Bank.
    /// </summary>
    public int RotateAndSpoilFish(bool isImmuneToSpoilage)
    {
        if (isImmuneToSpoilage)
        {
            CaFresh += CaSpoiling;
            CaSpoiling = 0;
            return 0;
        }

        int spoiled = CaSpoiling;
        CaSpoiling = CaFresh;
        CaFresh = 0;
        return spoiled;
    }

    public void AddHuongUoc(HuongUocHandEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _huongUocCards.Add(entry);
    }

    public HuongUocHandEntry? FindHuongUoc(string instanceId) =>
        _huongUocCards.FirstOrDefault(e => e.InstanceId == instanceId);

    public HuongUocHandEntry RemoveHuongUoc(string instanceId)
    {
        int idx = _huongUocCards.FindIndex(e => e.InstanceId == instanceId);
        if (idx < 0)
        {
            throw new InvalidMoveException(ErrorCode.CardNotFound, $"HuongUoc card {instanceId} not found in hand.");
        }

        HuongUocHandEntry entry = _huongUocCards[idx];
        _huongUocCards.RemoveAt(idx);
        return entry;
    }

    public IReadOnlyList<HuongUocHandEntry> RemoveAllHuongUoc()
    {
        var removed = _huongUocCards.ToArray();
        _huongUocCards.Clear();
        return removed;
    }

    public int CountRaw() =>
        _rawNonCa[ResourceType.Lua] +
        _rawNonCa[ResourceType.Tre] +
        _rawNonCa[ResourceType.Gom] +
        _rawNonCa[ResourceType.To] +
        CaFresh +
        CaSpoiling;

    public int CountGoods() =>
        _goods[GoodsType.LuaSilk] +
        _goods[GoodsType.GomMen] +
        _goods[GoodsType.Mam];

    /// <summary>
    /// Total resource + luxury goods cards in hand (used for the 7-card NuocLon discard rule).
    /// </summary>
    public int CountTotal() => CountRaw() + CountGoods();

    public int CountHiddenVpCards() => _huongUocCards.Count(e => e.Card.IsHiddenVpCard);

    public bool HasRaw(IReadOnlyDictionary<ResourceType, int> required)
    {
        foreach ((ResourceType res, int qty) in required)
        {
            if (qty > 0 && GetRaw(res) < qty)
                return false;
        }

        return true;
    }

    public bool HasGoods(IReadOnlyDictionary<GoodsType, int> required)
    {
        foreach ((GoodsType goods, int qty) in required)
        {
            if (qty > 0 && GetGoods(goods) < qty)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Computes exact raw and luxury payment plan when building with optional luxury substitution
    /// (GDD Section 4: 1 luxury good counts as 2 raw resources of any kind).
    /// </summary>
    public bool TryComputeBuildPayment(
        IReadOnlyDictionary<ResourceType, int> cost,
        IReadOnlyDictionary<GoodsType, int>? luxurySubstitution,
        int goodsBuildValue,
        out Dictionary<ResourceType, int> rawToPay,
        out Dictionary<GoodsType, int> goodsToPay)
    {
        rawToPay = new Dictionary<ResourceType, int>();
        goodsToPay = new Dictionary<GoodsType, int>();

        int luxuryCredit = 0;
        if (luxurySubstitution is not null)
        {
            foreach ((GoodsType goods, int qty) in luxurySubstitution)
            {
                if (qty < 0 || GetGoods(goods) < qty)
                    return false;
                if (qty > 0)
                {
                    goodsToPay[goods] = qty;
                    luxuryCredit += qty * goodsBuildValue;
                }
            }
        }

        int totalDeficit = 0;
        foreach ((ResourceType res, int needed) in cost)
        {
            if (needed <= 0) continue;
            int available = GetRaw(res);
            int payRaw = Math.Min(available, needed);
            if (payRaw > 0)
            {
                rawToPay[res] = payRaw;
            }

            totalDeficit += needed - payRaw;
        }

        if (totalDeficit > luxuryCredit)
        {
            return false;
        }

        // If luxury credit exceeds deficit, player still spends the specified luxury goods
        // and can save raw cards up to the remaining credit
        int surplusCredit = luxuryCredit - totalDeficit;
        if (surplusCredit > 0)
        {
            foreach (ResourceType res in rawToPay.Keys.ToArray())
            {
                if (surplusCredit <= 0) break;
                int reduce = Math.Min(rawToPay[res], surplusCredit);
                rawToPay[res] -= reduce;
                surplusCredit -= reduce;
                if (rawToPay[res] == 0)
                {
                    rawToPay.Remove(res);
                }
            }
        }

        return true;
    }

    public bool CanAffordCost(
        IReadOnlyDictionary<ResourceType, int> cost,
        int goodsBuildValue)
    {
        int deficit = 0;
        foreach ((ResourceType res, int needed) in cost)
        {
            if (needed <= 0) continue;
            int have = GetRaw(res);
            if (have < needed)
            {
                deficit += needed - have;
            }
        }

        if (deficit == 0) return true;
        return CountGoods() * goodsBuildValue >= deficit;
    }

    public Hand Clone() => new(this);
}
