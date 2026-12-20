namespace LangNghe.Core.Domain.Structures;

public sealed class Boat : PathPiece
{
    public Boat(string edgeId, string ownerId)
        : base(edgeId, ownerId)
    {
    }

    public override string PieceKind => "Boat";
    public override bool CanPlaceOn(bool isRiverEdge) => isRiverEdge;
    public override int GetChainWeight() => 2;
    public override int BoatCountContribution => 1;
    public override PathPiece Clone() => new Boat(EdgeId, OwnerId);
}
