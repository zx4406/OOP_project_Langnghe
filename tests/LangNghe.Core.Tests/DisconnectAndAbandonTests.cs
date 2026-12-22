using LangNghe.Core.Algorithms;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Tests.TestDoubles;
using Xunit;

namespace LangNghe.Core.Tests;

public sealed class DisconnectAndAbandonTests
{
    [Fact]
    public void TemporarilyAway_StillProducesOnOthersRolls_AndAutoDiscardsOnRoll7()
    {
        // Arrange
        var engine = new GameEngine();
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.RollDice);
        Player roller = state.GetCurrentPlayer();
        Player awayPlayer = state.Players.First(p => p.Id != roller.Id);

        // Pick a tile adjacent to awayPlayer's building with a valid number token
        Building awayBldg = state.Board.GetBuildingsOwnedBy(awayPlayer.Id).First();
        Tile prodTile = state.Board.Topology.Vertices[awayBldg.VertexId].AdjacentTileIds
            .Select(tid => state.Board.Tiles[tid])
            .First(t => t.NumberToken.HasValue && t.TileId != state.Board.NuocLonTileId);
        int token = prodTile.NumberToken!.Value;
        int d1 = Math.Clamp(token / 2, 1, 6);
        int d2 = token - d1;

        // Mark awayPlayer as TemporarilyAway and give them 8 cards (so roll 7 will auto-discard 4)
        engine.Apply(state, new SetAwayAction(awayPlayer.Id, IsAway: true));
        Assert.Equal(PlayerPresence.TemporarilyAway, awayPlayer.Presence);

        int resBefore = awayPlayer.Hand.GetRaw(prodTile.ProducedResource!.Value);

        // Act 1: Roller rolls prodTile's number -> awayPlayer STILL receives production!
        var rollState = new GameState(
            "away-prod", 1, state.Config, state.Board.Clone(), state.Bank.Clone(),
            state.Players.Select(p => p.Clone()), state.TurnState.Clone(),
            state.HuongUocDeck.Clone(), state.ActiveHoiLangs.Select(s => s.Clone()),
            new ScriptedRng([d1, d2]));

        engine.Apply(rollState, new RollDiceAction(roller.Id));
        Assert.True(rollState.GetPlayer(awayPlayer.Id).Hand.GetRaw(prodTile.ProducedResource.Value) > resBefore);

        // Act 2: Next state rolls 7 while awayPlayer holds 8 cards -> auto-discards 4 immediately (no NuocLonDiscard wait!)
        GameState sevenState = TestGameFactory.CreateCustomPlayState(
            TurnPhase.RollDice,
            scriptedRng: new ScriptedRng([3, 4])); // sum = 7
        Player sRoller = sevenState.GetCurrentPlayer();
        Player sAway = sevenState.Players.First(p => p.Id != sRoller.Id);
        foreach (Player p in sevenState.Players)
        {
            foreach (ResourceType res in Enum.GetValues<ResourceType>())
            {
                int c = p.Hand.GetRaw(res);
                if (c > 0) p.PayRaw(res, c, sevenState.Bank);
            }
        }

        TestGameFactory.GrantRawFromBank(sevenState, sAway, ResourceType.Lua, 8);
        engine.Apply(sevenState, new SetAwayAction(sAway.Id, IsAway: true));

        ActionResult roll7 = engine.Apply(sevenState, new RollDiceAction(sRoller.Id));

        // Assert 2: Auto-discarded 4 cards and skipped straight to NuocLonMove!
        Assert.True(roll7.Succeeded);
        Assert.Equal(4, sAway.Hand.CountTotal());
        Assert.Equal(TurnPhase.NuocLonMove, sevenState.TurnState.Phase);
        Assert.Contains(roll7.Events, e => e.Code == EventCode.CardsDiscarded && e.ActorPlayerId == sAway.Id && e.PublicPayload["auto"] == "true");
    }

    [Fact]
    public void ThreeMissedTurns_ConvertsToAbandoned_ReturningHandDeckAndHoiLangWhileBlockingBoard()
    {
        // Arrange
        var engine = new GameEngine();
        int[] rolls = Enumerable.Repeat(2, 40).ToArray();
        GameState state = TestGameFactory.CreateCustomPlayState(
            TurnPhase.RollDice,
            activeHoiLangTypes: [HoiLangType.GiuDe, HoiLangType.DoiTuanPhu],
            scriptedRng: new ScriptedRng(rolls));

        Player p1 = state.GetCurrentPlayer();
        Player p2 = state.Players[(state.TurnState.CurrentPlayerIndex + 1) % state.Players.Count];

        // Give p2 resources, goods, a HuongUoc card, and a HoiLang card
        TestGameFactory.GrantRawFromBank(state, p2, ResourceType.Lua, 3);
        TestGameFactory.GrantGoodsFromBank(state, p2, GoodsType.Mam, 2);
        p2.Hand.AddHuongUoc(new HuongUocHandEntry("AB_CARD", new DongKhoiCard(), drawnOnTurnNumber: 0));
        for (int i = 0; i < 3; i++) p2.RecordDikeBuilt();
        engine.Scoring.EvaluateHoiLangs(state);
        Assert.Equal(p2.Id, state.ActiveHoiLangs[0].HolderPlayerId);

        int deckCountBefore = state.HuongUocDeck.Count;
        string p2Vertex = state.Board.GetBuildingsOwnedBy(p2.Id).First().VertexId;
        string adjToP2 = state.Board.Topology.Vertices[p2Vertex].AdjacentVertexIds[0];

        // Mark p2 TemporarilyAway; each time turn passes p2, MissedTurns increments (1, 2, 3 -> Abandoned!)
        engine.Apply(state, new SetAwayAction(p2.Id, IsAway: true));

        // Act: Play 3 full rounds of active turns so p2 misses 3 consecutive turns
        for (int turn = 0; turn < 9; turn++)
        {
            if (p2.IsAbandoned) break;
            string curr = state.GetCurrentPlayer().Id;
            if (state.TurnState.Phase == TurnPhase.RollDice)
            {
                engine.Apply(state, new RollDiceAction(curr));
            }
            if (state.TurnState.Phase == TurnPhase.Trade)
            {
                engine.Apply(state, new EndPhaseAction(curr));
            }
            if (state.TurnState.Phase == TurnPhase.BuildAndAction)
            {
                engine.Apply(state, new EndPhaseAction(curr));
            }
        }

        // Assert
        Assert.True(p2.IsAbandoned);
        Assert.Equal(0, p2.Hand.CountTotal());
        Assert.Empty(p2.Hand.HuongUocCards);
        Assert.Equal(deckCountBefore + 1, state.HuongUocDeck.Count);
        Assert.Null(state.ActiveHoiLangs[0].HolderPlayerId); // HoiLang returned to table!

        // Bank conservation still intact
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            Assert.Equal(19, TestGameFactory.TotalRawInSystem(state, res));
        }

        // Abandoned building STILL blocks distance rule and longest chain
        Assert.True(state.Board.Buildings.ContainsKey(p2Vertex));
        InvalidMoveException distEx = Assert.Throws<InvalidMoveException>(() =>
            state.Board.PlaceBuilding(new Nha(adjToP2, p1.Id), isSetup: true));
        Assert.Equal(ErrorCode.DistanceRuleViolated, distEx.ErrorCode);

        // Verify abandoned building still splits another player's chain (3 boats: e0-e1-e2; block at v12 at distance 2 from startV)
        var calc = new LongestChainCalculator();
        Board splitBoard = new(state.Board.Topology, state.Board.Tiles.Values, state.Board.RiverEdgeIds, state.Board.NuocLonTileId);
        string e0 = splitBoard.RiverEdgeIds[0];
        string e1 = splitBoard.RiverEdgeIds[1];
        string e2 = splitBoard.RiverEdgeIds[2];
        EdgeTopology t0 = splitBoard.Topology.Edges[e0];
        EdgeTopology t1 = splitBoard.Topology.Edges[e1];
        string v01 = t0.VertexA == t1.VertexA || t0.VertexA == t1.VertexB ? t0.VertexA : t0.VertexB;
        string startV = t0.GetOtherVertex(v01);
        string v12 = t1.GetOtherVertex(v01);
        splitBoard.PlaceBuilding(new Nha(startV, p1.Id), isSetup: true);
        splitBoard.PlacePathPiece(new Boat(e0, p1.Id), isSetup: false);
        splitBoard.PlacePathPiece(new Boat(e1, p1.Id), isSetup: false);
        splitBoard.PlacePathPiece(new Boat(e2, p1.Id), isSetup: false);
        Assert.Equal(6, calc.CalculateForPlayer(splitBoard, p1.Id));
        splitBoard.PlaceBuilding(new Nha(v12, p2.Id), isSetup: true); // abandoned owner p2
        Assert.Equal(4, calc.CalculateForPlayer(splitBoard, p1.Id));
    }

    [Fact]
    public void LastPlayerStanding_WhenAllOpponentsAbandon_WinsImmediately()
    {
        // Arrange
        var engine = new GameEngine();
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.BuildAndAction);
        string survivorId = state.Players[0].Id;

        // Act: Players 2, 3, and 4 abandon
        engine.Apply(state, new AbandonAction(state.Players[1].Id));
        Assert.Null(state.WinnerId);

        engine.Apply(state, new AbandonAction(state.Players[2].Id));
        Assert.Null(state.WinnerId);

        ActionResult finalAbandon = engine.Apply(state, new AbandonAction(state.Players[3].Id));

        // Assert
        Assert.True(finalAbandon.Succeeded);
        Assert.Equal(survivorId, state.WinnerId);
        Assert.Equal(TurnPhase.Finished, state.TurnState.Phase);
        Assert.Contains(finalAbandon.Events, e =>
            e.Code == EventCode.GameWon &&
            e.ActorPlayerId == survivorId &&
            e.PublicPayload["reason"] == "LastPlayerStanding");
    }
}
