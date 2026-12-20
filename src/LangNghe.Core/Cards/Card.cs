namespace LangNghe.Core.Cards;

public abstract class Card
{
    public string CardKey { get; }

    protected Card(string cardKey)
    {
        if (string.IsNullOrWhiteSpace(cardKey))
        {
            throw new ArgumentException("CardKey is required.", nameof(cardKey));
        }

        CardKey = cardKey;
    }

    public abstract Card Clone();
}
