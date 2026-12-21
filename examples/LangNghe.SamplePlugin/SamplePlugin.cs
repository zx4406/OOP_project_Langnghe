using LangNghe.AI;
using LangNghe.AI.Personalities;
using LangNghe.AI.Plugins;
using LangNghe.AI.Strategies;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Events;
using LangNghe.Core.Messages;
using LangNghe.Core.Plugins;
using LangNghe.Core.Views;

namespace LangNghe.SamplePlugin;

/// <summary>
/// Live OCP sample DLL plugin: registers a custom IBotPlayer strategy ("AggressiveBuilder")
/// and a custom IGameEventObserver into the running server via plugins/*.dll with
/// zero edits to LangNghe.Core, LangNghe.AI, or LangNghe.Server.
/// </summary>
public sealed class SamplePlugin : ILangNghePlugin, IBotPlugin
{
    public string Name => "LangNghe Sample Extension Pack";
    public string Version => "1.0.0";
    public string Description => "Adds AggressiveBuilder bot strategy and SamplePluginEventObserver via dynamic DLL loading.";

    public void RegisterCore(HuongUocFactory huongUocFactory, IGameEventBus eventBus)
    {
        eventBus.Subscribe(new SamplePluginEventObserver());
    }

    public void RegisterBots(BotFactory botFactory)
    {
        botFactory.Register("AggressiveBuilder", personality => new AggressiveBuilderBotStrategy(personality));
    }
}

/// <summary>
/// Example custom IBotPlayer strategy favoring rapid Dinh/Nha/XuongNghe construction
/// while strictly consuming PlayerView only (never raw GameState).
/// </summary>
public sealed class AggressiveBuilderBotStrategy : BotStrategyBase
{
    public AggressiveBuilderBotStrategy(BotPersonality personality)
        : base(personality)
    {
    }

    public override string DifficultyKey => "AggressiveBuilder";

    public override GameAction ChooseAction(PlayerView view, IRng rng)
    {
        IReadOnlyList<GameAction> legalActions = view.LegalActions;
        if (legalActions.Count == 0)
        {
            throw new InvalidOperationException("No legal actions available for AggressiveBuilderBotStrategy.");
        }

        // Prioritize VP-generating upgrades and buildings first
        GameAction? upgrade = legalActions.FirstOrDefault(a => a is UpgradeDinhAction);
        if (upgrade is not null) return upgrade;

        GameAction? buildNha = legalActions.FirstOrDefault(a => a is BuildNhaAction);
        if (buildNha is not null) return buildNha;

        GameAction? xuong = legalActions.FirstOrDefault(a => a is AttachXuongNgheAction);
        if (xuong is not null) return xuong;

        GameAction? craft = legalActions.FirstOrDefault(a => a is CraftGoodsAction);
        if (craft is not null) return craft;

        GameAction? nonEnd = legalActions.FirstOrDefault(a => a is not EndPhaseAction and not EndChoPhienFreeTradeAction);
        return nonEnd ?? legalActions[0];
    }
}

/// <summary>
/// Example custom IGameEventObserver registered by an external plugin DLL.
/// </summary>
public sealed class SamplePluginEventObserver : IGameEventObserver
{
    public int ObservedBuildEvents { get; private set; }

    public void OnGameEvent(GameEvent gameEvent)
    {
        if (gameEvent.Code is EventCode.NhaBuilt or EventCode.DinhUpgraded or EventCode.XuongNgheAttached)
        {
            ObservedBuildEvents++;
        }
    }
}
