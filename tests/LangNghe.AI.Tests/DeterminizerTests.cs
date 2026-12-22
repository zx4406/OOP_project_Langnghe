using LangNghe.AI.Determinization;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Views;
using Xunit;

namespace LangNghe.AI.Tests;

public sealed class DeterminizerTests
{
    [Fact]
    public void Determinize_PreservesAllPublicStateBotPrivateHandAndTotalCardConservation()
    {
        // Arrange
        var setup = new GameSetup();
        var engine = new GameEngine();
        var viewBuilder = new ViewBuilder();
        var gen = new LegalActionGenerator();
        var determinizer = new GameStateDeterminizer();

        GameState realState = setup.CreateNewGame(
            "det-01",
            seed: 606,
            GameConfig.CreateDefault(),
            [
                new("P1", "BacTu", ClanId.LyTruong, "#B8332A", true),
                new("P2", "CoBa", ClanId.ThuongLai, "#245C84", true),
                new("P3", "ChuNam", ClanId.ThoCa, "#2E7D4F", true),
                new("P4", "CauSau", ClanId.ChaiLuoi, "#C78A1F", true)
            ]);

        // Advance through RollFirstPlayer and Setup into RollDice
        while (realState.TurnState.Phase is TurnPhase.RollFirstPlayer or TurnPhase.Setup)
        {
            string actorId = realState.TurnState.Phase == TurnPhase.RollFirstPlayer
                ? realState.TurnState.PendingPlayers.OrderBy(id => id, StringComparer.Ordinal).First()
                : realState.GetCurrentPlayer().Id;
            engine.Apply(realState, gen.Generate(realState, actorId)[0]);
        }

        // Give viewer P1 specific private cards (spoiling Ca, fresh Ca, luxury goods, HuongUoc)
        // and opponents distinct hidden cards
        Player realP1 = realState.GetPlayer("P1");
        int existingCa = realP1.Hand.GetRaw(ResourceType.Ca);
        if (existingCa > 0) realP1.PayRaw(ResourceType.Ca, existingCa, realState.Bank);
        realP1.ReceiveRaw(ResourceType.Ca, 2, realState.Bank);
        realP1.Hand.RotateAndSpoilFish(isImmuneToSpoilage: false);
        realP1.ReceiveRaw(ResourceType.Ca, 1, realState.Bank);
        realP1.ReceiveGoods(GoodsType.LuaSilk, 2, realState.Bank);
        realP1.Hand.AddHuongUoc(new HuongUocHandEntry("P1_HU", new DongKhoiCard(), drawnOnTurnNumber: 0));

        Player realP2 = realState.GetPlayer("P2");
        realP2.ReceiveRaw(ResourceType.Gom, 3, realState.Bank);
        realP2.ReceiveGoods(GoodsType.Mam, 1, realState.Bank);
        realP2.Hand.AddHuongUoc(new HuongUocHandEntry("P2_HU", new TuanPhuCard(), drawnOnTurnNumber: 0));

        PlayerView p1View = viewBuilder.BuildForPlayer(realState, "P1");

        // Act
        GameState det = determinizer.Determinize(p1View, new DeterministicRng(999));

        // Assert: Public state preserved 100%
        Assert.Equal(realState.Board.Tiles.Count, det.Board.Tiles.Count);
        Assert.Equal(realState.Board.NuocLonTileId, det.Board.NuocLonTileId);
        Assert.Equal(realState.Board.RiverEdgeIds, det.Board.RiverEdgeIds);
        Assert.Equal(realState.Board.Buildings.Count, det.Board.Buildings.Count);
        Assert.Equal(realState.Board.PathPieces.Count, det.Board.PathPieces.Count);
        Assert.Equal(realState.TurnState.Phase, det.TurnState.Phase);
        Assert.Equal(realState.HuongUocDeck.Count, det.HuongUocDeck.Count);

        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            Assert.Equal(realState.Bank.GetRawCount(res), det.Bank.GetRawCount(res));
            int totalInDet = det.Bank.GetRawCount(res) + det.Players.Sum(p => p.Hand.GetRaw(res));
            Assert.Equal(19, totalInDet);
        }

        foreach (GoodsType g in Enum.GetValues<GoodsType>())
        {
            Assert.Equal(realState.Bank.GetGoodsCount(g), det.Bank.GetGoodsCount(g));
            int totalInDet = det.Bank.GetGoodsCount(g) + det.Players.Sum(p => p.Hand.GetGoods(g));
            Assert.Equal(12, totalInDet);
        }

        // Assert: Viewer's exact private hand preserved
        Player detP1 = det.GetPlayer("P1");
        Assert.Equal(1, detP1.Hand.CaFresh);
        Assert.Equal(2, detP1.Hand.CaSpoiling);
        Assert.Equal(2, detP1.Hand.GetGoods(GoodsType.LuaSilk));
        Assert.Single(detP1.Hand.HuongUocCards);
        Assert.Equal("P1_HU", detP1.Hand.HuongUocCards[0].InstanceId);

        // Assert: Opponent total card counts match public PlayerView counts
        foreach (Player realOpp in realState.Players.Where(p => p.Id != "P1"))
        {
            Player detOpp = det.GetPlayer(realOpp.Id);
            Assert.Equal(realOpp.Hand.CountRaw(), detOpp.Hand.CountRaw());
            Assert.Equal(realOpp.Hand.CountGoods(), detOpp.Hand.CountGoods());
            Assert.Equal(realOpp.Hand.HuongUocCards.Count, detOpp.Hand.HuongUocCards.Count);
        }
    }

    [Fact]
    public void CreateRolloutSamples_ProducesIndependentSimulatableClonesWithoutMutatingRealState()
    {
        // Arrange
        var setup = new GameSetup();
        var engine = new GameEngine();
        var viewBuilder = new ViewBuilder();
        var gen = new LegalActionGenerator();
        var determinizer = new GameStateDeterminizer();

        GameState realState = setup.CreateNewGame(
            "det-rollout",
            seed: 777,
            GameConfig.CreateDefault(),
            [
                new("P1", "BacTu", ClanId.LyTruong, "#B8332A", true),
                new("P2", "CoBa", ClanId.ThuongLai, "#245C84", true),
                new("P3", "ChuNam", ClanId.ThoCa, "#2E7D4F", true)
            ]);

        while (realState.TurnState.Phase is TurnPhase.RollFirstPlayer or TurnPhase.Setup)
        {
            string actorId = realState.TurnState.Phase == TurnPhase.RollFirstPlayer
                ? realState.TurnState.PendingPlayers.OrderBy(id => id, StringComparer.Ordinal).First()
                : realState.GetCurrentPlayer().Id;
            engine.Apply(realState, gen.Generate(realState, actorId)[0]);
        }

        string activeId = realState.GetCurrentPlayer().Id;
        PlayerView view = viewBuilder.BuildForPlayer(realState, activeId);
        int realEventSeqBefore = (int)realState.EventSequence;

        // Act: Create 3 rollout samples and simulate RollDice on each sample
        IReadOnlyList<GameState> samples = determinizer.CreateRolloutSamples(view, new DeterministicRng(1234), sampleCount: 3);
        foreach (GameState sample in samples)
        {
            ActionResult simResult = engine.Apply(sample, new RollDiceAction(activeId));
            Assert.True(simResult.Succeeded);
        }

        // Assert: All 3 samples progressed independently while realState remained untouched in RollDice
        Assert.Equal(3, samples.Count);
        Assert.Equal(TurnPhase.RollDice, realState.TurnState.Phase);
        Assert.Equal(realEventSeqBefore, realState.EventSequence);
        Assert.All(samples, s => Assert.NotEqual(TurnPhase.RollDice, s.TurnState.Phase));
    }

    [Fact]
    public void Determinize_PreservesSeveredPathsChoPhienMarketPendingPlayersAndHuongUocPlayedThisTurn()
    {
        // Arrange (BUG-BE-13)
        var setup = new GameSetup();
        var engine = new GameEngine();
        var viewBuilder = new ViewBuilder();
        var gen = new LegalActionGenerator();
        var determinizer = new GameStateDeterminizer();

        GameState realState = setup.CreateNewGame(
            "det-reg-13",
            seed: 909,
            GameConfig.CreateDefault(),
            [
                new("P1", "BacTu", ClanId.LyTruong, "#B8332A", true),
                new("P2", "CoBa", ClanId.ThuongLai, "#245C84", true),
                new("P3", "ChuNam", ClanId.ThoCa, "#2E7D4F", true)
            ]);

        while (realState.TurnState.Phase is TurnPhase.RollFirstPlayer or TurnPhase.Setup)
        {
            string actorId = realState.TurnState.Phase == TurnPhase.RollFirstPlayer
                ? realState.TurnState.PendingPlayers.OrderBy(id => id, StringComparer.Ordinal).First()
                : realState.GetCurrentPlayer().Id;
            engine.Apply(realState, gen.Generate(realState, actorId)[0]);
        }

        // Severed path piece + ChoPhienMarket pending players + HuongUocPlayedThisTurn
        string severedEdge = realState.Board.Topology.Edges.Keys
            .First(eid => !realState.Board.IsRiverEdge(eid) &&
                          !realState.Board.PathPieces.ContainsKey(eid) &&
                          !realState.Board.CanPlacePathPiece(new LangNghe.Core.Domain.Structures.Road(eid, "P1"), isSetup: false));
        realState.Board.RestorePathPiece(new LangNghe.Core.Domain.Structures.Road(severedEdge, "P1"));
        realState.GetPlayer("P1").MarkHuongUocPlayedThisTurn();
        realState.TurnState.TransitionTo(TurnPhase.ChoPhienMarket);
        realState.TurnState.SetPendingPlayers(["P1", "P2", "P3"]);

        PlayerView view = viewBuilder.BuildForPlayer(realState, "P1");

        // Act
        GameState det = determinizer.Determinize(view, new DeterministicRng(42));

        // Assert
        Assert.True(det.Board.PathPieces.ContainsKey(severedEdge));
        Assert.Equal(TurnPhase.ChoPhienMarket, det.TurnState.Phase);
        Assert.Contains("P1", det.TurnState.PendingPlayers);
        Assert.Contains("P2", det.TurnState.PendingPlayers);
        Assert.Contains("P3", det.TurnState.PendingPlayers);
        Assert.True(det.GetPlayer("P1").HuongUocPlayedThisTurn);
    }
}
