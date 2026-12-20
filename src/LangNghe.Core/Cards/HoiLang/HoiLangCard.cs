using LangNghe.Core.Common;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Cards.HoiLang;

public abstract class HoiLangCard : Card
{
    public HoiLangType Type { get; }
    public abstract bool StealAllowed { get; }
    public abstract int Threshold { get; }

    protected HoiLangCard(HoiLangType type)
        : base(type.ToString())
    {
        Type = type;
    }

    public abstract int GetMetric(GameState state, Player player);

    public virtual bool IsAchieved(GameState state, Player player) =>
        !player.IsAbandoned && GetMetric(state, player) >= Threshold;

    public virtual string FormatProgress(GameState state, Player player) =>
        $"{GetMetric(state, player)}/{Threshold}";

    public static IReadOnlyList<HoiLangCard> CreateAll() =>
    [
        new BachNgheCard(),
        new DuongLangDaiNhatCard(),
        new LangVenSongCard(),
        new DaiPhuCard(),
        new GiuDeCard(),
        new DinhBaGianCard(),
        new XuongLangCard(),
        new LangMamCard(),
        new MuaBoiThuCard(),
        new DoiTuanPhuCard()
    ];

    public static HoiLangCard FromType(HoiLangType type) => type switch
    {
        HoiLangType.BachNghe => new BachNgheCard(),
        HoiLangType.DuongLangDaiNhat => new DuongLangDaiNhatCard(),
        HoiLangType.LangVenSong => new LangVenSongCard(),
        HoiLangType.DaiPhu => new DaiPhuCard(),
        HoiLangType.GiuDe => new GiuDeCard(),
        HoiLangType.DinhBaGian => new DinhBaGianCard(),
        HoiLangType.XuongLang => new XuongLangCard(),
        HoiLangType.LangMam => new LangMamCard(),
        HoiLangType.MuaBoiThu => new MuaBoiThuCard(),
        HoiLangType.DoiTuanPhu => new DoiTuanPhuCard(),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };
}
