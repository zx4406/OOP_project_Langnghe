using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Core.Domain.Structures;

public abstract class Building
{
    public string VertexId { get; }
    public string OwnerId { get; }
    public bool HasXuongNghe { get; private set; }
    public bool XuongNgheUsedThisTurn { get; private set; }

    protected Building(string vertexId, string ownerId, bool hasXuongNghe = false, bool xuongNgheUsedThisTurn = false)
    {
        if (string.IsNullOrWhiteSpace(vertexId))
            throw new ArgumentException("VertexId is required.", nameof(vertexId));
        if (string.IsNullOrWhiteSpace(ownerId))
            throw new ArgumentException("OwnerId is required.", nameof(ownerId));

        VertexId = vertexId;
        OwnerId = ownerId;
        HasXuongNghe = hasXuongNghe;
        XuongNgheUsedThisTurn = xuongNgheUsedThisTurn;
    }

    public abstract string BuildingKind { get; }
    public abstract int VictoryPoints { get; }
    public abstract int GetProductionYield();

    public virtual DinhBenefit? Benefit => null;
    public virtual bool CanUpgradeToDinh => false;
    public virtual int NhaCountContribution => 0;
    public virtual int DinhCountContribution => 0;

    public void AttachXuongNghe()
    {
        if (HasXuongNghe)
        {
            throw new InvalidMoveException(ErrorCode.XuongNgheAlreadyAttached,
                $"Building at {VertexId} already has a XuongNghe attached.");
        }

        HasXuongNghe = true;
        XuongNgheUsedThisTurn = false;
    }

    public void UseXuongNghe()
    {
        if (!HasXuongNghe)
        {
            throw new InvalidMoveException(ErrorCode.NoXuongNghe,
                $"Building at {VertexId} does not have a XuongNghe.");
        }

        if (XuongNgheUsedThisTurn)
        {
            throw new InvalidMoveException(ErrorCode.XuongNgheAlreadyUsed,
                $"XuongNghe at {VertexId} has already been used this turn.");
        }

        XuongNgheUsedThisTurn = true;
    }

    public void ResetTurnUsage()
    {
        XuongNgheUsedThisTurn = false;
    }

    public abstract Building Clone();
}
