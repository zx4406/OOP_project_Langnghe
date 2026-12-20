using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Cards.HuongUoc;

public sealed class MuaVangCard : HuongUocCard
{
    public MuaVangCard() : base(HuongUocType.MuaVang) { }

    public override bool CanPlay(GameState state, Player player, PlayHuongUocAction action, out ErrorCode errorCode, out string errorMessage)
    {
        if (!action.ChosenNumber.HasValue || action.ChosenNumber.Value < 2 || action.ChosenNumber.Value > 12 || action.ChosenNumber.Value == 7)
        {
            errorCode = ErrorCode.InvalidAction;
            errorMessage = "MuaVang requires ChosenNumber between 2 and 12 excluding 7.";
            return false;
        }

        errorCode = default;
        errorMessage = string.Empty;
        return true;
    }

    public override IReadOnlyList<GameEvent> Apply(GameState state, Player player, PlayHuongUocAction action)
    {
        int chosenNumber = action.ChosenNumber!.Value;
        var demanded = new Dictionary<ResourceType, int>();

        foreach (Tile tile in state.Board.Tiles.Values)
        {
            if (tile.NumberToken != chosenNumber || tile.TileId == state.Board.NuocLonTileId)
            {
                continue;
            }

            ResourceType? res = tile.ProducedResource;
            if (!res.HasValue)
            {
                continue;
            }

            foreach (string vertexId in state.Board.Topology.TileVertices[tile.TileId])
            {
                if (state.Board.Buildings.TryGetValue(vertexId, out Building? b) && b.OwnerId == player.Id)
                {
                    demanded[res.Value] = demanded.GetValueOrDefault(res.Value) + b.GetProductionYield();
                }
            }
        }

        var grantedSummary = new List<string>();
        foreach ((ResourceType res, int qty) in demanded)
        {
            int actual = Math.Min(qty, state.Bank.GetRawCount(res));
            if (actual > 0)
            {
                player.ReceiveRaw(res, actual, state.Bank);
                grantedSummary.Add($"{res}:{actual}");
            }
        }

        return
        [
            state.CreateEvent(
                EventCode.ResourcesProduced,
                EventVisibility.Public,
                player.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["source"] = nameof(HuongUocType.MuaVang),
                    ["chosenNumber"] = chosenNumber.ToString(),
                    ["granted"] = string.Join(",", grantedSummary)
                })
        ];
    }

    public override Card Clone() => new MuaVangCard();
}
