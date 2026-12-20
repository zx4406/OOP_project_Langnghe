using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Core.Cards;

/// <summary>
/// Generic deck supporting Fisher-Yates shuffle via IRng and deep cloning.
/// </summary>
public sealed class Deck<TCard> where TCard : Card
{
    private readonly List<TCard> _cards;

    public Deck(IEnumerable<TCard> cards)
    {
        _cards = new List<TCard>(cards);
    }

    public int Count => _cards.Count;
    public bool IsEmpty => _cards.Count == 0;
    public IReadOnlyList<TCard> Cards => _cards;

    public void Shuffle(IRng rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        for (int i = _cards.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (_cards[i], _cards[j]) = (_cards[j], _cards[i]);
        }
    }

    public TCard Draw()
    {
        if (_cards.Count == 0)
        {
            throw new InvalidMoveException(ErrorCode.HuongUocDeckEmpty, "Cannot draw from an empty deck.");
        }

        int lastIndex = _cards.Count - 1;
        TCard card = _cards[lastIndex];
        _cards.RemoveAt(lastIndex);
        return card;
    }

    public void AddToBottom(TCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        _cards.Insert(0, card);
    }

    public void AddToTop(TCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        _cards.Add(card);
    }

    public Deck<TCard> Clone() => new(_cards.Select(c => (TCard)c.Clone()));
}
