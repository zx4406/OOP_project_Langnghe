using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;

namespace LangNghe.Core.Cards.HoiLang;

public sealed class BachNgheCard : HoiLangCard
{
    public BachNgheCard() : base(HoiLangType.BachNghe) { }

    public override bool StealAllowed => false;
    public override int Threshold => 4;

    public override int GetMetric(GameState state, Player player)
    {
        var distinctResources = new HashSet<ResourceType>();
        foreach (Building building in state.Board.GetBuildingsOwnedBy(player.Id))
        {
            VertexTopology vertex = state.Board.Topology.Vertices[building.VertexId];
            foreach (string tileId in vertex.AdjacentTileIds)
            {
                ResourceType? resource = state.Board.Tiles[tileId].ProducedResource;
                if (resource.HasValue)
                {
                    distinctResources.Add(resource.Value);
                }
            }
        }

        return distinctResources.Count;
    }

    public override Card Clone() => new BachNgheCard();
}
