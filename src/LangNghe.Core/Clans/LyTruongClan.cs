using LangNghe.Core.Common;

namespace LangNghe.Core.Clans;

public sealed class LyTruongClan : Clan
{
    public override ClanId Id => ClanId.LyTruong;
    public override int GetHoiLangVictoryPointBonus() => 1;
}
