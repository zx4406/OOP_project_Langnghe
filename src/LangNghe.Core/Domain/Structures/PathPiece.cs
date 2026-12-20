namespace LangNghe.Core.Domain.Structures;

public abstract class PathPiece
{
    public string EdgeId { get; }
    public string OwnerId { get; }

    protected PathPiece(string edgeId, string ownerId)
    {
        if (string.IsNullOrWhiteSpace(edgeId))
            throw new ArgumentException("EdgeId is required.", nameof(edgeId));
        if (string.IsNullOrWhiteSpace(ownerId))
            throw new ArgumentException("OwnerId is required.", nameof(ownerId));

        EdgeId = edgeId;
        OwnerId = ownerId;
    }

    public abstract string PieceKind { get; }
    public abstract bool CanPlaceOn(bool isRiverEdge);
    public abstract int GetChainWeight();
    public virtual int RoadCountContribution => 0;
    public virtual int BoatCountContribution => 0;
    public abstract PathPiece Clone();
}
