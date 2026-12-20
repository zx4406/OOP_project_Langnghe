using LangNghe.AI.Personalities;
using LangNghe.AI.Strategies;
using LangNghe.Core.Common.Exceptions;

namespace LangNghe.AI;

/// <summary>
/// Registry/Factory for Bot AI strategies supporting Live OCP (GDD Section 16.2 &amp; 16.6):
/// register new IBotPlayer strategies via a single Register() call at Composition Root
/// with zero edits to GameEngine or existing bot strategies.
/// </summary>
public sealed class BotFactory
{
    private readonly Dictionary<string, Func<BotPersonality, IBotPlayer>> _registry =
        new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> RegisteredKeys => _registry.Keys;

    public static BotFactory CreateDefault()
    {
        var factory = new BotFactory();
        factory.Register("Easy", personality => new EasyBotStrategy(personality));
        factory.Register("Normal", personality => new NormalBotStrategy(personality));
        factory.Register("Hard", personality => new HardBotStrategy(personality));
        return factory;
    }

    public void Register(string key, Func<BotPersonality, IBotPlayer> creator)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Bot strategy key is required.", nameof(key));
        }

        ArgumentNullException.ThrowIfNull(creator);
        _registry[key.Trim()] = creator;
    }

    public bool IsRegistered(string key) =>
        !string.IsNullOrWhiteSpace(key) && _registry.ContainsKey(key.Trim());

    public IBotPlayer Create(string key, BotPersonality personality)
    {
        ArgumentNullException.ThrowIfNull(personality);

        if (string.IsNullOrWhiteSpace(key) || !_registry.TryGetValue(key.Trim(), out Func<BotPersonality, IBotPlayer>? creator))
        {
            throw new ConfigInvalidException($"Bot strategy '{key}' is not registered in BotFactory.");
        }

        return creator(personality);
    }
}
