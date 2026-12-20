using LangNghe.Core.Common;

namespace LangNghe.Core.Clans;

public sealed class TamTangClan : Clan
{
    public override ClanId Id => ClanId.TamTang;

    // Each time crafting LuaSilk, receives +1 bonus To from Bank if available
    public override int GetSilkCraftBonusTo() => 1;
}
