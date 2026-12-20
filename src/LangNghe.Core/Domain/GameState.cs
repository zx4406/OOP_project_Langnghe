using LangNghe.Core.Cards;
using LangNghe.Core.Cards.HoiLang;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Domain;

public sealed class HoiLangSlot
{
    public HoiLangCard Card { get; }
    public string? HolderPlayerId { get; private set; }
    public int HolderMetric { get; private set; }

    public HoiLangSlot(HoiLangCard card, string? holderPlayerId = null, int holderMetric = 0)
    {
        Card = card ?? throw new ArgumentNullException(nameof(card));
        HolderPlayerId = holderPlayerId;
        HolderMetric = holderMetric;
    }

    public void AssignTo(string playerId, int metric)
    {
        HolderPlayerId = playerId;
        HolderMetric = metric;
    }

    public void UpdateMetric(int metric)
    {
        HolderMetric = metric;
    }

    public void ClearHolder()
    {
        HolderPlayerId = null;
        HolderMetric = 0;
    }

    public HoiLangSlot Clone() => new((HoiLangCard)Card.Clone(), HolderPlayerId, HolderMetric);
}

/// <summary>
/// Root Aggregate holding the complete authoritative state of a Lang Nghe match.
/// Supports deep Clone() (including IRng state) for replay verification and Monte Carlo AI.
/// </summary>
public sealed class GameState
{
    private readonly List<Player> _players;
    private readonly List<HoiLangSlot> _activeHoiLangs;
    private readonly List<TradeOffer> _tradeOffers;

    public string GameId { get; }
    public int Seed { get; }
    public GameConfig Config { get; }
    public Board Board { get; }
    public Bank Bank { get; }
    public TurnState TurnState { get; }
    public Deck<HuongUocCard> HuongUocDeck { get; }
    public IRng Rng { get; }

    public string? WinnerId { get; private set; }
    public long EventSequence { get; private set; }
    public int NextCardInstanceSeq { get; private set; }
    public int NextTradeOfferSeq { get; private set; }

    public IReadOnlyList<Player> Players => _players;
    public IReadOnlyList<HoiLangSlot> ActiveHoiLangs => _activeHoiLangs;
    public IReadOnlyList<TradeOffer> TradeOffers => _tradeOffers;

    public GameState(
        string gameId,
        int seed,
        GameConfig config,
        Board board,
        Bank bank,
        IEnumerable<Player> players,
        TurnState turnState,
        Deck<HuongUocCard> huongUocDeck,
        IEnumerable<HoiLangSlot> activeHoiLangs,
        IRng rng)
    {
        if (string.IsNullOrWhiteSpace(gameId))
            throw new ArgumentException("GameId is required.", nameof(gameId));

        GameId = gameId;
        Seed = seed;
        Config = config ?? throw new ArgumentNullException(nameof(config));
        Board = board ?? throw new ArgumentNullException(nameof(board));
        Bank = bank ?? throw new ArgumentNullException(nameof(bank));
        _players = new List<Player>(players);
        if (_players.Count < 2)
            throw new ArgumentException("At least 2 players are required.", nameof(players));

        TurnState = turnState ?? throw new ArgumentNullException(nameof(turnState));
        HuongUocDeck = huongUocDeck ?? throw new ArgumentNullException(nameof(huongUocDeck));
        _activeHoiLangs = new List<HoiLangSlot>(activeHoiLangs);
        _tradeOffers = [];
        Rng = rng ?? throw new ArgumentNullException(nameof(rng));
    }

    private GameState(GameState source)
    {
        GameId = source.GameId;
        Seed = source.Seed;
        Config = source.Config;
        Board = source.Board.Clone();
        Bank = source.Bank.Clone();
        _players = source._players.Select(p => p.Clone()).ToList();
        TurnState = source.TurnState.Clone();
        HuongUocDeck = source.HuongUocDeck.Clone();
        _activeHoiLangs = source._activeHoiLangs.Select(s => s.Clone()).ToList();
        _tradeOffers = source._tradeOffers.Select(t => t.Clone()).ToList();
        Rng = source.Rng.Clone();
        WinnerId = source.WinnerId;
        EventSequence = source.EventSequence;
        NextCardInstanceSeq = source.NextCardInstanceSeq;
        NextTradeOfferSeq = source.NextTradeOfferSeq;
    }

    public Player GetPlayer(string playerId)
    {
        Player? player = _players.FirstOrDefault(p => p.Id == playerId);
        if (player is null)
        {
            throw new InvalidMoveException(ErrorCode.InvalidAction, $"Player {playerId} does not exist in this game.");
        }

        return player;
    }

    public int GetPlayerIndex(string playerId)
    {
        for (int i = 0; i < _players.Count; i++)
        {
            if (_players[i].Id == playerId)
                return i;
        }

        throw new InvalidMoveException(ErrorCode.InvalidAction, $"Player {playerId} does not exist in this game.");
    }

    public Player GetCurrentPlayer() => _players[TurnState.CurrentPlayerIndex];

    public string AllocateCardInstanceId() => $"HU_{++NextCardInstanceSeq}";

    public string AllocateTradeOfferId() => $"TR_{++NextTradeOfferSeq}";

    public GameEvent CreateEvent(
        EventCode code,
        EventVisibility visibility,
        string? actorPlayerId,
        string? targetPlayerId = null,
        IReadOnlyDictionary<string, string>? publicPayload = null,
        IReadOnlyDictionary<string, string>? privatePayload = null)
    {
        long seq = ++EventSequence;
        return new GameEvent(
            Sequence: seq,
            TurnNumber: TurnState.TurnNumber,
            Code: code,
            Visibility: visibility,
            ActorPlayerId: actorPlayerId,
            TargetPlayerId: targetPlayerId,
            PublicPayload: publicPayload ?? new Dictionary<string, string>(),
            PrivatePayload: privatePayload);
    }

    public void AddTradeOffer(TradeOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        _tradeOffers.Add(offer);
    }

    public TradeOffer GetTradeOffer(string offerId)
    {
        TradeOffer? offer = _tradeOffers.FirstOrDefault(o => o.Id == offerId);
        if (offer is null)
        {
            throw new InvalidMoveException(ErrorCode.TradeNotPending, $"TradeOffer {offerId} does not exist.");
        }

        return offer;
    }

    public IReadOnlyList<TradeOffer> CancelPendingTradeOffers(Func<TradeOffer, bool>? predicate = null)
    {
        var cancelled = new List<TradeOffer>();
        foreach (TradeOffer offer in _tradeOffers)
        {
            if (offer.Status == TradeOfferStatus.Pending && (predicate is null || predicate(offer)))
            {
                offer.Cancel();
                cancelled.Add(offer);
            }
        }

        return cancelled;
    }

    public void SetWinner(string playerId)
    {
        if (WinnerId is not null)
        {
            return;
        }

        WinnerId = playerId;
        if (TurnState.Phase != TurnPhase.Finished)
        {
            TurnState.TransitionTo(TurnPhase.Finished);
        }
    }

    public void RestoreSequences(long eventSequence, int nextCardInstanceSeq, int nextTradeOfferSeq)
    {
        if (eventSequence < 0 || nextCardInstanceSeq < 0 || nextTradeOfferSeq < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(eventSequence), "Sequence counters cannot be negative.");
        }

        EventSequence = eventSequence;
        NextCardInstanceSeq = nextCardInstanceSeq;
        NextTradeOfferSeq = nextTradeOfferSeq;
    }

    public GameState Clone() => new(this);
}
