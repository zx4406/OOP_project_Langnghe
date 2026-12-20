namespace LangNghe.Core.Domain.Structures;

public sealed class Road : PathPiece
{
    public Road(string edgeId, string ownerId)
        : base(edgeId, ownerId)
    {
    }

    public override string PieceKind => "Road";
    public override bool CanPlaceOn(bool isRiverEdge) => !isRiverEdge;
    public override int GetChainWeight() => 1;
    public override int RoadCountContribution => 1;
    public override PathPiece Clone() => new Road(EdgeId, OwnerId);
}
