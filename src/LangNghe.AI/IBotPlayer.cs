using LangNghe.AI.Personalities;
using LangNghe.Core.Common;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;

namespace LangNghe.AI;

/// <summary>
/// Strategy interface for all Bot AI implementations (GDD Section 14.4 &amp; 16.2).
/// STRICT RULE: Bots receive ONLY the hidden-information-safe PlayerView and IRng,
/// NEVER the authoritative GameState.
/// </summary>
public interface IBotPlayer
{
    string DifficultyKey { get; }
    BotPersonality Personality { get; }
    GameAction ChooseAction(PlayerView view, IRng rng);
}
