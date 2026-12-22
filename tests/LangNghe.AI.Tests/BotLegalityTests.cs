using LangNghe.AI;
using LangNghe.AI.Personalities;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;
using Xunit;

namespace LangNghe.AI.Tests;

public sealed class BotLegalityTests
{
    [Theory]
    [InlineData("Easy", 111)]
    [InlineData("Normal", 222)]
    [InlineData("Hard", 333)]
    public void AllDifficultiesAndAllFivePersonalities_NeverProduceIllegalActions(string difficultyKey, int seed)
    {
        // Arrange: Test two 4-player lineups covering all 5 personalities (BacTu, CoBa, ChuNam, CauSau, DiBay)
        BotPersonality[][] lineups =
        [
            [BotPersonality.BacTu, BotPersonality.CoBa, BotPersonality.ChuNam, BotPersonality.CauSau],
            [BotPersonality.DiBay, BotPersonality.BacTu, BotPersonality.CoBa, BotPersonality.ChuNam]
        ];

        BotFactory factory = BotFactory.CreateDefault();
        var setup = new GameSetup();
        var engine = new GameEngine();
        var viewBuilder = new ViewBuilder();

        foreach (BotPersonality[] lineup in lineups)
        {
            IReadOnlyList<PlayerSetupInfo> infos = lineup
                .Select((pers, i) => new PlayerSetupInfo($"B{i + 1}", pers.DisplayName, pers.ClanId, "#B8332A", IsBot: true))
                .ToList();

            Dictionary<string, IBotPlayer> bots = lineup
                .Select((pers, i) => (Id: $"B{i + 1}", Bot: factory.Create(difficultyKey, pers)))
                .ToDictionary(x => x.Id, x => x.Bot, StringComparer.Ordinal);

            GameState state = setup.CreateNewGame($"ai-{difficultyKey}-{seed}", seed, GameConfig.CreateDefault(), infos);
            var botRng = new DeterministicRng(seed + 17);

            // Act & Assert: Run 90 bot decisions through PlayerView-only interface -> every single action MUST succeed
            int steps = 0;
            while (state.TurnState.Phase != TurnPhase.Finished && steps < 90)
            {
                string actorId = PickActingBotId(state);
                PlayerView view = viewBuilder.BuildForPlayer(state, actorId);
                Assert.NotEmpty(view.LegalActions);

                GameAction chosen = bots[actorId].ChooseAction(view, botRng);
                Assert.Equal(actorId, chosen.PlayerId);
                Assert.IsNotType<TimeoutAction>(chosen);

                ActionResult result = engine.Apply(state, chosen);
                Assert.True(result.Succeeded,
                    $"Bot {difficultyKey}/{bots[actorId].Personality.CodeName} produced illegal action {chosen} at step {steps} (phase {state.TurnState.Phase}).");
                steps++;
            }

            Assert.True(steps > 20, "Bot game must advance through Setup and multiple gameplay turns.");
        }
    }

    [Fact]
    public void LiveOcp_RegisterCustomBotPlayerViaBotFactory_RunsWithoutModifyingEngineOrStrategies()
    {
        // Arrange
        BotFactory factory = BotFactory.CreateDefault();
        factory.Register("CustomGreedyBuilder", personality => new CustomGreedyBuilderBot(personality));

        Assert.True(factory.IsRegistered("CustomGreedyBuilder"));
        IBotPlayer customBot = factory.Create("CustomGreedyBuilder", BotPersonality.DiBay);

        var setup = new GameSetup();
        var engine = new GameEngine();
        var viewBuilder = new ViewBuilder();
        GameState state = setup.CreateNewGame(
            "ocp-bot-test",
            seed: 707,
            GameConfig.CreateDefault(),
            [
                new("P1", "Custom", ClanId.TamTang, "#B8332A", true),
                new("P2", "BacTu", ClanId.LyTruong, "#245C84", true),
                new("P3", "CoBa", ClanId.ThuongLai, "#2E7D4F", true)
            ]);
        IBotPlayer easyBot = factory.Create("Easy", BotPersonality.BacTu);
        var rng = new DeterministicRng(707);

        // Act: Play 40 steps with customBot controlling P1
        int customTurnsTaken = 0;
        for (int step = 0; step < 40 && state.TurnState.Phase != TurnPhase.Finished; step++)
        {
            string actorId = PickActingBotId(state);
            PlayerView view = viewBuilder.BuildForPlayer(state, actorId);
            IBotPlayer bot = actorId == "P1" ? customBot : easyBot;

            GameAction action = bot.ChooseAction(view, rng);
            if (actorId == "P1") customTurnsTaken++;

            ActionResult result = engine.Apply(state, action);
            Assert.True(result.Succeeded);
        }

        // Assert
        Assert.Equal("CustomGreedyBuilder", customBot.DifficultyKey);
        Assert.True(customTurnsTaken > 5);

        // Unknown bot strategy key throws ConfigInvalidException
        ConfigInvalidException unknownEx = Assert.Throws<ConfigInvalidException>(() =>
            factory.Create("DoesNotExistBot", BotPersonality.BacTu));
        Assert.Equal(ErrorCode.InvalidConfig, unknownEx.ErrorCode);
    }

    private static string PickActingBotId(GameState state)
    {
        if (state.TurnState.Phase is TurnPhase.RollFirstPlayer or TurnPhase.NuocLonDiscard or TurnPhase.ChoPhienFreeTrade)
        {
            return state.TurnState.PendingPlayers.OrderBy(id => id, StringComparer.Ordinal).First();
        }

        return state.GetCurrentPlayer().Id;
    }

    private sealed class CustomGreedyBuilderBot(BotPersonality personality) : IBotPlayer
    {
        public string DifficultyKey => "CustomGreedyBuilder";
        public BotPersonality Personality { get; } = personality;

        public GameAction ChooseAction(PlayerView view, IRng rng)
        {
            // Prefer building/upgrading/crafting over ending phase
            GameAction? build = view.LegalActions.FirstOrDefault(a =>
                a is UpgradeDinhAction or BuildNhaAction or AttachXuongNgheAction or CraftGoodsAction or BuildRoadAction or BuildBoatAction);
            return build ?? view.LegalActions[0];
        }
    }
}
