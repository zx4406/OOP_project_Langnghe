using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Core.Domain;

public sealed class TradeOffer
{
    private readonly HashSet<string> _declinedByPlayerIds;

    public string Id { get; }
    public string FromPlayerId { get; }
    public string? ToPlayerId { get; }
    public IReadOnlyDictionary<ResourceType, int> GiveRaw { get; }
    public IReadOnlyDictionary<GoodsType, int> GiveGoods { get; }
    public IReadOnlyDictionary<ResourceType, int> WantRaw { get; }
    public IReadOnlyDictionary<GoodsType, int> WantGoods { get; }
    public int CreatedOnTurn { get; }
    public TradeOfferStatus Status { get; private set; }
    public IReadOnlyCollection<string> DeclinedByPlayerIds => _declinedByPlayerIds;

    public TradeOffer(
        string id,
        string fromPlayerId,
        string? toPlayerId,
        IReadOnlyDictionary<ResourceType, int> giveRaw,
        IReadOnlyDictionary<GoodsType, int> giveGoods,
        IReadOnlyDictionary<ResourceType, int> wantRaw,
        IReadOnlyDictionary<GoodsType, int> wantGoods,
        int createdOnTurn,
        TradeOfferStatus status = TradeOfferStatus.Pending,
        IEnumerable<string>? declinedByPlayerIds = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("TradeOffer Id is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(fromPlayerId))
            throw new ArgumentException("FromPlayerId is required.", nameof(fromPlayerId));

        int totalGive = giveRaw.Values.Sum() + giveGoods.Values.Sum();
        int totalWant = wantRaw.Values.Sum() + wantGoods.Values.Sum();
        if (giveRaw.Values.Any(v => v < 0) || giveGoods.Values.Any(v => v < 0) ||
            wantRaw.Values.Any(v => v < 0) || wantGoods.Values.Any(v => v < 0))
        {
            throw new InvalidMoveException(ErrorCode.InvalidTrade, "Trade quantities cannot be negative.");
        }

        if (totalGive <= 0 || totalWant <= 0)
        {
            throw new InvalidMoveException(ErrorCode.TradeGiftForbidden,
                "Trade must give at least one card and request at least one card.");
        }

        Id = id;
        FromPlayerId = fromPlayerId;
        ToPlayerId = toPlayerId;
        GiveRaw = new Dictionary<ResourceType, int>(giveRaw.Where(kv => kv.Value > 0));
        GiveGoods = new Dictionary<GoodsType, int>(giveGoods.Where(kv => kv.Value > 0));
        WantRaw = new Dictionary<ResourceType, int>(wantRaw.Where(kv => kv.Value > 0));
        WantGoods = new Dictionary<GoodsType, int>(wantGoods.Where(kv => kv.Value > 0));
        CreatedOnTurn = createdOnTurn;
        Status = status;
        _declinedByPlayerIds = declinedByPlayerIds is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(declinedByPlayerIds.Where(idStr => !string.IsNullOrWhiteSpace(idStr)), StringComparer.Ordinal);
    }

    public bool HasDeclined(string playerId) => _declinedByPlayerIds.Contains(playerId);

    public void RecordDecline(string playerId)
    {
        EnsurePending();
        if (string.IsNullOrWhiteSpace(playerId))
            throw new ArgumentException("PlayerId is required.", nameof(playerId));

        if (!_declinedByPlayerIds.Add(playerId))
        {
            throw new InvalidMoveException(ErrorCode.InvalidTrade,
                $"Player {playerId} has already declined trade offer {Id}.");
        }
    }

    public void Accept()
    {
        EnsurePending();
        Status = TradeOfferStatus.Accepted;
    }

    public void Decline()
    {
        EnsurePending();
        Status = TradeOfferStatus.Declined;
    }

    public void Cancel()
    {
        if (Status == TradeOfferStatus.Pending)
        {
            Status = TradeOfferStatus.Cancelled;
        }
    }

    private void EnsurePending()
    {
        if (Status != TradeOfferStatus.Pending)
        {
            throw new InvalidMoveException(ErrorCode.TradeNotPending, $"TradeOffer {Id} is no longer pending.");
        }
    }

    public TradeOffer Clone() => new(
        Id,
        FromPlayerId,
        ToPlayerId,
        GiveRaw,
        GiveGoods,
        WantRaw,
        WantGoods,
        CreatedOnTurn,
        Status,
        _declinedByPlayerIds);
}
