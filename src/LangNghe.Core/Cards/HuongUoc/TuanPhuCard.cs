using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Cards.HuongUoc;

public sealed class TuanPhuCard : HuongUocCard
{
    public TuanPhuCard() : base(HuongUocType.TuanPhu) { }

    public override bool CanPlay(GameState state, Player player, PlayHuongUocAction action, out ErrorCode errorCode, out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(action.TargetTileId))
        {
            errorCode = ErrorCode.InvalidTile;
            errorMessage = "TuanPhu requires a TargetTileId.";
            return false;
        }

        if (!state.Board.CanMoveNuocLon(action.TargetTileId))
        {
            if (!state.Board.Tiles.ContainsKey(action.TargetTileId))
            {
                errorCode = ErrorCode.InvalidTile;
                errorMessage = $"Tile {action.TargetTileId} does not exist.";
            }
            else if (action.TargetTileId == state.Board.NuocLonTileId)
            {
                errorCode = ErrorCode.NuocLonSameTile;
                errorMessage = "NuocLon must move to a different tile.";
            }
            else
            {
                errorCode = ErrorCode.TileProtectedByDike;
                errorMessage = $"Tile {action.TargetTileId} is protected by a Dike.";
            }

            return false;
        }

        errorCode = default;
        errorMessage = string.Empty;
        return true;
    }

    public override IReadOnlyList<GameEvent> Apply(GameState state, Player player, PlayHuongUocAction action)
    {
        var events = new List<GameEvent>();
        Tile destination = state.Board.MoveNuocLon(action.TargetTileId!);
        player.RecordTuanPhuPlayed();

        events.Add(state.CreateEvent(
            EventCode.NuocLonMoved,
            EventVisibility.Public,
            player.Id,
            publicPayload: new Dictionary<string, string>
            {
                ["tileId"] = destination.TileId,
                ["source"] = nameof(HuongUocType.TuanPhu)
            }));

        ResourceType? alluvial = destination.ProducedResource;
        if (alluvial.HasValue && state.Bank.HasEnoughRaw(alluvial.Value, 1))
        {
            player.ReceiveRaw(alluvial.Value, 1, state.Bank);
            events.Add(state.CreateEvent(
                EventCode.AlluvialBonusGranted,
                EventVisibility.Public,
                player.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["resource"] = alluvial.Value.ToString(),
                    ["amount"] = "1"
                }));
        }

        return events;
    }

    public override Card Clone() => new TuanPhuCard();
}
