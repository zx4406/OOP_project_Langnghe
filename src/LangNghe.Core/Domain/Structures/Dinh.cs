using LangNghe.Core.Common;

namespace LangNghe.Core.Domain.Structures;

public sealed class Dinh : Building
{
    private readonly DinhBenefit _benefit;

    public Dinh(
        string vertexId,
        string ownerId,
        DinhBenefit benefit,
        bool hasXuongNghe = false,
        bool xuongNgheUsedThisTurn = false)
        : base(vertexId, ownerId, hasXuongNghe, xuongNgheUsedThisTurn)
    {
        _benefit = benefit;
    }

    public override string BuildingKind => "Dinh";
    public override int VictoryPoints => 2;
    public override int GetProductionYield() => 2;
    public override DinhBenefit? Benefit => _benefit;
    public override int DinhCountContribution => 1;

    public override Building Clone() => new Dinh(VertexId, OwnerId, _benefit, HasXuongNghe, XuongNgheUsedThisTurn);
}
