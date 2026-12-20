using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Core.Cards.HuongUoc;

/// <summary>
/// Registry/Factory for HuongUoc cards supporting Live OCP:
/// register custom card subclasses at Composition Root without modifying GameEngine or Deck.
/// </summary>
public sealed class HuongUocFactory
{
    private readonly Dictionary<string, Func<HuongUocCard>> _registry = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> RegisteredKeys => _registry.Keys;

    public static HuongUocFactory CreateDefault()
    {
        var factory = new HuongUocFactory();
        factory.Register(HuongUocType.TuanPhu, () => new TuanPhuCard());
        factory.Register(HuongUocType.GiupNhau, () => new GiupNhauCard());
        factory.Register(HuongUocType.DongKhoi, () => new DongKhoiCard());
        factory.Register(HuongUocType.KhuyenHoc, () => new KhuyenHocCard());
        factory.Register(HuongUocType.MoDuong, () => new MoDuongCard());
        factory.Register(HuongUocType.DapDeKhan, () => new DapDeKhanCard());
        factory.Register(HuongUocType.ThuMua, () => new ThuMuaCard());
        factory.Register(HuongUocType.MuaVang, () => new MuaVangCard());
        factory.Register(HuongUocType.BiaTienSi, () => new DiemAnCard(HuongUocType.BiaTienSi));
        factory.Register(HuongUocType.VanChi, () => new DiemAnCard(HuongUocType.VanChi));
        factory.Register(HuongUocType.MieuTho, () => new DiemAnCard(HuongUocType.MieuTho));
        return factory;
    }

    public void Register(string key, Func<HuongUocCard> creator)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Card key is required.", nameof(key));
        ArgumentNullException.ThrowIfNull(creator);
        _registry[key] = creator;
    }

    public void Register(HuongUocType type, Func<HuongUocCard> creator) =>
        Register(type.ToString(), creator);

    public bool IsRegistered(string key) => _registry.ContainsKey(key);

    public HuongUocCard Create(string key)
    {
        if (!_registry.TryGetValue(key, out Func<HuongUocCard>? creator))
        {
            throw new ConfigInvalidException($"HuongUoc card key '{key}' is not registered in HuongUocFactory.");
        }

        return creator();
    }

    public HuongUocCard Create(HuongUocType type) => Create(type.ToString());

    public Deck<HuongUocCard> CreateDefaultDeck(GameConfig config, IRng rng)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(rng);

        var cards = new List<HuongUocCard>();
        foreach ((HuongUocType type, int count) in config.HuongUocDeckCounts.OrderBy(kv => kv.Key))
        {
            for (int i = 0; i < count; i++)
            {
                cards.Add(Create(type));
            }
        }

        var deck = new Deck<HuongUocCard>(cards);
        deck.Shuffle(rng);
        return deck;
    }
}
