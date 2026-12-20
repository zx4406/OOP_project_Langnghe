using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Cards.HuongUoc;

public sealed class MoDuongCard : HuongUocCard
{
    public MoDuongCard() : base(HuongUocType.MoDuong) { }

    public override bool CanPlay(GameState state, Player player, PlayHuongUocAction action, out ErrorCode errorCode, out string errorMessage)
    {
        if (action.TargetEdgeIds is null || action.TargetEdgeIds.Count == 0 || action.TargetEdgeIds.Count > 2)
        {
            errorCode = ErrorCode.InvalidEdge;
            errorMessage = "MoDuong requires 1 or 2 TargetEdgeIds.";
            return false;
        }

        // Simulate sequentially on a cloned board so the 2nd edge may connect to the 1st
        Board simBoard = state.Board.Clone();
        int roadsLeft = player.GetStock(PieceStockType.Road);
        int boatsLeft = player.GetStock(PieceStockType.Boat);

        foreach (string edgeId in action.TargetEdgeIds)
        {
            if (!simBoard.Topology.Edges.ContainsKey(edgeId))
            {
                errorCode = ErrorCode.InvalidEdge;
                errorMessage = $"Edge {edgeId} does not exist.";
                return false;
            }

            bool isRiver = simBoard.IsRiverEdge(edgeId);
            PathPiece piece;
            if (isRiver)
            {
                if (boatsLeft <= 0)
                {
                    errorCode = ErrorCode.InsufficientStock;
                    errorMessage = "Insufficient Boat stock for MoDuong.";
                    return false;
                }

                boatsLeft--;
                piece = new Boat(edgeId, player.Id);
            }
            else
            {
                if (roadsLeft <= 0)
                {
                    errorCode = ErrorCode.InsufficientStock;
                    errorMessage = "Insufficient Road stock for MoDuong.";
                    return false;
                }

                roadsLeft--;
                piece = new Road(edgeId, player.Id);
            }

            if (!simBoard.CanPlacePathPiece(piece, isSetup: false))
            {
                errorCode = ErrorCode.InvalidEdge;
                errorMessage = $"Cannot place {piece.PieceKind} on edge {edgeId} for MoDuong.";
                return false;
            }

            simBoard.PlacePathPiece(piece, isSetup: false);
        }

        errorCode = default;
        errorMessage = string.Empty;
        return true;
    }

    public override IReadOnlyList<GameEvent> Apply(GameState state, Player player, PlayHuongUocAction action)
    {
        var events = new List<GameEvent>();
        foreach (string edgeId in action.TargetEdgeIds!)
        {
            bool isRiver = state.Board.IsRiverEdge(edgeId);
            if (isRiver)
            {
                player.ConsumeStock(PieceStockType.Boat);
                state.Board.PlacePathPiece(new Boat(edgeId, player.Id), isSetup: false);
                events.Add(state.CreateEvent(
                    EventCode.BoatBuilt,
                    EventVisibility.Public,
                    player.Id,
                    publicPayload: new Dictionary<string, string>
                    {
                        ["edgeId"] = edgeId,
                        ["free"] = "true"
                    }));
            }
            else
            {
                player.ConsumeStock(PieceStockType.Road);
                state.Board.PlacePathPiece(new Road(edgeId, player.Id), isSetup: false);
                events.Add(state.CreateEvent(
                    EventCode.RoadBuilt,
                    EventVisibility.Public,
                    player.Id,
                    publicPayload: new Dictionary<string, string>
                    {
                        ["edgeId"] = edgeId,
                        ["free"] = "true"
                    }));
            }
        }

        return events;
    }

    public override Card Clone() => new MoDuongCard();
}
