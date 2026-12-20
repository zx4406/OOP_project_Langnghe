using LangNghe.Core.Common;

namespace LangNghe.Core.Clans;

public sealed class ThoCaClan : Clan
{
    public override ClanId Id => ClanId.ThoCa;

    // XuongNghe costs only 1 Tre + 1 To (waives 1 Gom)
    public override IReadOnlyDictionary<ResourceType, int> GetXuongNgheCost(GameConfig config) =>
        config.Costs.XuongNgheThoCa;
}
