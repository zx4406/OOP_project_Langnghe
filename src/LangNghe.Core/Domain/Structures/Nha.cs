namespace LangNghe.Core.Domain.Structures;

public sealed class Nha : Building
{
    public Nha(string vertexId, string ownerId, bool hasXuongNghe = false, bool xuongNgheUsedThisTurn = false)
        : base(vertexId, ownerId, hasXuongNghe, xuongNgheUsedThisTurn)
    {
    }

    public override string BuildingKind => "Nha";
    public override int VictoryPoints => 1;
    public override int GetProductionYield() => 1;
    public override bool CanUpgradeToDinh => true;
    public override int NhaCountContribution => 1;

    public override Building Clone() => new Nha(VertexId, OwnerId, HasXuongNghe, XuongNgheUsedThisTurn);
}
