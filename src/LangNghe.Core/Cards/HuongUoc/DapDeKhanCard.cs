using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Cards.HuongUoc;

public sealed class DapDeKhanCard : HuongUocCard
{
    public DapDeKhanCard() : base(HuongUocType.DapDeKhan) { }

    public override bool CanPlay(GameState state, Player player, PlayHuongUocAction action, out ErrorCode errorCode, out string errorMessage)
    {
        if (action.TargetTileIds is null || action.TargetTileIds.Count == 0 || action.TargetTileIds.Count > 2)
        {
            errorCode = ErrorCode.InvalidTile;
            errorMessage = "DapDeKhan requires 1 or 2 TargetTileIds.";
            return false;
        }

        if (action.TargetTileIds.Distinct(StringComparer.Ordinal).Count() != action.TargetTileIds.Count)
        {
            errorCode = ErrorCode.DikeAlreadyExists;
            errorMessage = "DapDeKhan target tiles must be distinct.";
            return false;
        }

        if (player.GetStock(PieceStockType.Dike) < action.TargetTileIds.Count)
        {
            errorCode = ErrorCode.InsufficientStock;
            errorMessage = "Insufficient Dike stock for DapDeKhan.";
            return false;
        }

        foreach (string tileId in action.TargetTileIds)
        {
            if (!state.Board.CanPlaceDike(tileId, player.Id))
            {
                errorCode = ErrorCode.DikeNotAdjacentToBuilding;
                errorMessage = $"Cannot place a Dike on tile {tileId}.";
                return false;
            }
        }

        errorCode = default;
        errorMessage = string.Empty;
        return true;
    }

    public override IReadOnlyList<GameEvent> Apply(GameState state, Player player, PlayHuongUocAction action)
    {
        var events = new List<GameEvent>();
        foreach (string tileId in action.TargetTileIds!)
        {
            player.ConsumeStock(PieceStockType.Dike);
            state.Board.PlaceDike(tileId, player.Id);
            player.RecordDikeBuilt();

            events.Add(state.CreateEvent(
                EventCode.DikeBuilt,
                EventVisibility.Public,
                player.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["tileId"] = tileId,
                    ["free"] = "true"
                }));
        }

        return events;
    }

    public override Card Clone() => new DapDeKhanCard();
}
