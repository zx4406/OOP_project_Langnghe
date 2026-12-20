using LangNghe.Core.Common;

namespace LangNghe.Core.Clans;

public sealed class ChaiLuoiClan : Clan
{
    public override ClanId Id => ClanId.ChaiLuoi;

    public override bool IsFishImmuneToSpoilage() => true;

    public override bool IsFishImmuneToNuocLonDiscard() => true;
}
