using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Core.Domain;

/// <summary>
/// Rich Domain Bank enforcing card conservation and preventing negative supply.
/// </summary>
public sealed class Bank
{
    private readonly Dictionary<ResourceType, int> _rawSupply;
    private readonly Dictionary<GoodsType, int> _goodsSupply;
    private readonly Dictionary<ResourceType, int> _initialRawSupply;
    private readonly Dictionary<GoodsType, int> _initialGoodsSupply;

    public Bank(
        IReadOnlyDictionary<ResourceType, int> rawSupply,
        IReadOnlyDictionary<GoodsType, int> goodsSupply)
        : this(rawSupply, goodsSupply, rawSupply, goodsSupply)
    {
    }

    private Bank(
        IReadOnlyDictionary<ResourceType, int> rawSupply,
        IReadOnlyDictionary<GoodsType, int> goodsSupply,
        IReadOnlyDictionary<ResourceType, int> initialRawSupply,
        IReadOnlyDictionary<GoodsType, int> initialGoodsSupply)
    {
        _rawSupply = new Dictionary<ResourceType, int>();
        _initialRawSupply = new Dictionary<ResourceType, int>();
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            int count = rawSupply.GetValueOrDefault(res, 0);
            int initCount = initialRawSupply.GetValueOrDefault(res, 0);
            if (count < 0 || initCount < 0)
                throw new ArgumentOutOfRangeException(nameof(rawSupply), "Bank raw supply cannot be negative.");
            _rawSupply[res] = count;
            _initialRawSupply[res] = initCount;
        }

        _goodsSupply = new Dictionary<GoodsType, int>();
        _initialGoodsSupply = new Dictionary<GoodsType, int>();
        foreach (GoodsType goods in Enum.GetValues<GoodsType>())
        {
            int count = goodsSupply.GetValueOrDefault(goods, 0);
            int initCount = initialGoodsSupply.GetValueOrDefault(goods, 0);
            if (count < 0 || initCount < 0)
                throw new ArgumentOutOfRangeException(nameof(goodsSupply), "Bank goods supply cannot be negative.");
            _goodsSupply[goods] = count;
            _initialGoodsSupply[goods] = initCount;
        }
    }

    public IReadOnlyDictionary<ResourceType, int> RawSupply => _rawSupply;
    public IReadOnlyDictionary<GoodsType, int> GoodsSupply => _goodsSupply;
    public IReadOnlyDictionary<ResourceType, int> InitialRawSupply => _initialRawSupply;
    public IReadOnlyDictionary<GoodsType, int> InitialGoodsSupply => _initialGoodsSupply;

    public int GetRawCount(ResourceType resource) => _rawSupply[resource];
    public int GetGoodsCount(GoodsType goods) => _goodsSupply[goods];

    public bool HasEnoughRaw(ResourceType resource, int amount) => amount >= 0 && _rawSupply[resource] >= amount;
    public bool HasEnoughGoods(GoodsType goods, int amount) => amount >= 0 && _goodsSupply[goods] >= amount;

    public void DispenseRaw(ResourceType resource, int amount)
    {
        if (amount < 0)
            throw new InvalidMoveException(ErrorCode.InvalidAction, "Cannot dispense negative raw resources.");
        if (amount == 0)
            return;
        if (_rawSupply[resource] < amount)
        {
            throw new InvalidMoveException(ErrorCode.InsufficientBankSupply,
                $"Bank has only {_rawSupply[resource]} {resource}, requested {amount}.");
        }

        _rawSupply[resource] -= amount;
    }

    public void ReturnRaw(ResourceType resource, int amount)
    {
        if (amount < 0)
            throw new InvalidMoveException(ErrorCode.InvalidAction, "Cannot return negative raw resources.");
        if (amount == 0)
            return;
        _rawSupply[resource] += amount;
    }

    public void DispenseGoods(GoodsType goods, int amount)
    {
        if (amount < 0)
            throw new InvalidMoveException(ErrorCode.InvalidAction, "Cannot dispense negative luxury goods.");
        if (amount == 0)
            return;
        if (_goodsSupply[goods] < amount)
        {
            throw new InvalidMoveException(ErrorCode.InsufficientBankSupply,
                $"Bank has only {_goodsSupply[goods]} {goods}, requested {amount}.");
        }

        _goodsSupply[goods] -= amount;
    }

    public void ReturnGoods(GoodsType goods, int amount)
    {
        if (amount < 0)
            throw new InvalidMoveException(ErrorCode.InvalidAction, "Cannot return negative luxury goods.");
        if (amount == 0)
            return;
        _goodsSupply[goods] += amount;
    }

    public static Bank Restore(
        IReadOnlyDictionary<ResourceType, int> rawSupply,
        IReadOnlyDictionary<GoodsType, int> goodsSupply,
        IReadOnlyDictionary<ResourceType, int> initialRawSupply,
        IReadOnlyDictionary<GoodsType, int> initialGoodsSupply) =>
        new(rawSupply, goodsSupply, initialRawSupply, initialGoodsSupply);

    public Bank Clone() => new(_rawSupply, _goodsSupply, _initialRawSupply, _initialGoodsSupply);
}
