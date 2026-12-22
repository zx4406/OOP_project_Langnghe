using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Tests.TestDoubles;
using Xunit;

namespace LangNghe.Core.Tests;

public sealed class BankConservationTests
{
    [Fact]
    public void InitialGame_BankSuppliesMatchExactGddCounts_95RawAnd36Goods()
    {
        // Arrange
        GameState state = TestGameFactory.CreateFreshGame(seed: 101);

        // Act
        int totalRaw = Enum.GetValues<ResourceType>().Sum(r => state.Bank.GetRawCount(r));
        int totalGoods = Enum.GetValues<GoodsType>().Sum(g => state.Bank.GetGoodsCount(g));

        // Assert
        Assert.Equal(95, totalRaw);
        Assert.Equal(36, totalGoods);
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            Assert.Equal(19, state.Bank.GetRawCount(res));
        }

        foreach (GoodsType goods in Enum.GetValues<GoodsType>())
        {
            Assert.Equal(12, state.Bank.GetGoodsCount(goods));
        }
    }

    [Fact]
    public void BankConservation_AcrossSetupBuildCraftTradeSpoilAndAbandon_ConservesExactTotals()
    {
        // Arrange
        var engine = new GameEngine();
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.BuildAndAction);
        Player active = state.GetCurrentPlayer();
        Player other = state.Players.First(p => p.Id != active.Id);

        TestGameFactory.GrantRawFromBank(state, active, ResourceType.Tre, 4);
        TestGameFactory.GrantRawFromBank(state, active, ResourceType.Lua, 3);
        TestGameFactory.GrantRawFromBank(state, active, ResourceType.To, 4);
        TestGameFactory.GrantRawFromBank(state, active, ResourceType.Gom, 4);
        TestGameFactory.GrantRawFromBank(state, active, ResourceType.Ca, 4);
        TestGameFactory.GrantRawFromBank(state, other, ResourceType.Lua, 2);

        string ownVertex = state.Board.GetBuildingsOwnedBy(active.Id).First().VertexId;
        string legalEdge = TestGameFactory.FindRegularEdgeConnectedToPlayer(state.Board, active.Id);

        // Act: build road, attach workshop, craft LuaSilk, end turn (fish rotates), abandon another player
        engine.Apply(state, new BuildRoadAction(active.Id, legalEdge));
        engine.Apply(state, new AttachXuongNgheAction(active.Id, ownVertex));
        engine.Apply(state, new CraftGoodsAction(active.Id, ownVertex, GoodsType.LuaSilk));
        engine.Apply(state, new EndPhaseAction(active.Id));
        engine.Apply(state, new AbandonAction(other.Id));

        // Assert
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            Assert.Equal(19, TestGameFactory.TotalRawInSystem(state, res));
        }

        foreach (GoodsType goods in Enum.GetValues<GoodsType>())
        {
            Assert.Equal(12, TestGameFactory.TotalGoodsInSystem(state, goods));
        }

        Assert.Equal(0, other.Hand.CountTotal());
    }

    [Fact]
    public void BankShortage_SingleRecipient_ReceivesAllRemainingBankCards()
    {
        // Arrange
        var engine = new GameEngine();
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.RollDice);
        Player roller = state.GetCurrentPlayer();

        // Pick a tile adjacent to a building owned by roller that is NOT blocked by NuocLon and has a valid number token
        Building rollerBuilding = state.Board.GetBuildingsOwnedBy(roller.Id).First();
        Tile targetTile = state.Board.Topology.Vertices[rollerBuilding.VertexId].AdjacentTileIds
            .Select(tid => state.Board.Tiles[tid])
            .First(t => t.NumberToken.HasValue && t.TileId != state.Board.NuocLonTileId);
        ResourceType res = targetTile.ProducedResource!.Value;

        // Upgrade roller's Nha to Dinh so roller demands at least 2 cards of res
        state.Board.UpgradeToDinh(rollerBuilding.VertexId, roller.Id, DinhBenefit.ChoLang);

        // Remove any other players' buildings adjacent to tiles with the same number token and resource
        foreach (Tile t in state.Board.Tiles.Values.Where(t => t.NumberToken == targetTile.NumberToken && t.ProducedResource == res))
        {
            foreach (string vid in state.Board.Topology.TileVertices[t.TileId])
            {
                if (state.Board.Buildings.TryGetValue(vid, out Building? b) && b.OwnerId != roller.Id)
                {
                    state.GetPlayer(b.OwnerId).ApplyPresence(PlayerPresence.Abandoned);
                }
            }
        }

        // Drain Bank to exactly 1 remaining card of res (less than roller's demand of >= 2)
        int bankBefore = state.Bank.GetRawCount(res);
        Player sink = state.Players.First(p => p.Id != roller.Id);
        TestGameFactory.GrantRawFromBank(state, sink, res, bankBefore - 1);
        Assert.Equal(1, state.Bank.GetRawCount(res));

        int rollerBefore = roller.Hand.GetRaw(res);
        (int d1, int d2) = SplitDice(targetTile.NumberToken!.Value);
        GameState scriptedState = WithScriptedDice(state, d1, d2);

        // Act
        ActionResult result = engine.Apply(scriptedState, new RollDiceAction(roller.Id));

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(rollerBefore + 1, scriptedState.GetPlayer(roller.Id).Hand.GetRaw(res));
        Assert.Equal(0, scriptedState.Bank.GetRawCount(res));
        Assert.Contains(result.Events, e => e.Code == EventCode.BankShortage && e.PublicPayload["granted"] == "1");
        Assert.Equal(19, TestGameFactory.TotalRawInSystem(scriptedState, res));
    }

    [Fact]
    public void BankShortage_MultipleRecipients_NobodyReceivesShortResource()
    {
        // Arrange
        var engine = new GameEngine();
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.RollDice);
        Player p1 = state.GetCurrentPlayer();
        Player p2 = state.Players.First(p => p.Id != p1.Id);

        // Build a fresh controlled board where p1 and p2 both sit on the same target tile with token 6
        Tile targetTile = state.Board.Tiles.Values.First(t => t.NumberToken == 6 && t.TileId != state.Board.NuocLonTileId);
        ResourceType res = targetTile.ProducedResource!.Value;

        var freshBoard = new Board(state.Board.Topology, state.Board.Tiles.Values, state.Board.RiverEdgeIds, state.Board.NuocLonTileId);
        IReadOnlyList<string> tileVerts = freshBoard.Topology.TileVertices[targetTile.TileId];
        // Pick two non-adjacent vertices on the same hex (distance >= 2)
        string vA = tileVerts[0];
        string vB = tileVerts.First(v => v != vA && !freshBoard.Topology.Vertices[vA].AdjacentVertexIds.Contains(v));
        freshBoard.PlaceBuilding(new Nha(vA, p1.Id), isSetup: true);
        freshBoard.PlaceBuilding(new Nha(vB, p2.Id), isSetup: true);

        // Drain Bank to exactly 1 remaining card (demand is 2 from 2 distinct players -> shortage!)
        var freshBank = new Bank(state.Config.BankRawSupply, state.Config.BankGoodsSupply);
        var freshPlayers = state.Players.Select(p => p.Clone()).ToList();
        Player third = freshPlayers.First(p => p.Id != p1.Id && p.Id != p2.Id);
        int toDrain = freshBank.GetRawCount(res) - 1;
        third.ReceiveRaw(res, toDrain, freshBank);

        var controlledState = new GameState(
            "shortage-multi",
            1,
            state.Config,
            freshBoard,
            freshBank,
            freshPlayers,
            state.TurnState.Clone(),
            state.HuongUocDeck.Clone(),
            state.ActiveHoiLangs.Select(s => s.Clone()),
            new ScriptedRng([3, 3])); // sum = 6

        int p1Before = controlledState.GetPlayer(p1.Id).Hand.GetRaw(res);
        int p2Before = controlledState.GetPlayer(p2.Id).Hand.GetRaw(res);

        // Act
        ActionResult result = engine.Apply(controlledState, new RollDiceAction(p1.Id));

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(p1Before, controlledState.GetPlayer(p1.Id).Hand.GetRaw(res));
        Assert.Equal(p2Before, controlledState.GetPlayer(p2.Id).Hand.GetRaw(res));
        Assert.Equal(1, controlledState.Bank.GetRawCount(res));
        Assert.Contains(result.Events, e => e.Code == EventCode.BankShortage && e.PublicPayload["granted"] == "0");
    }

    [Fact]
    public void Bank_DispenseBeyondSupply_ThrowsInsufficientBankSupply()
    {
        // Arrange
        GameConfig config = GameConfig.CreateDefault();
        var bank = new Bank(config.BankRawSupply, config.BankGoodsSupply);

        // Act & Assert
        InvalidMoveException ex = Assert.Throws<InvalidMoveException>(() => bank.DispenseRaw(ResourceType.Lua, 20));
        Assert.Equal(ErrorCode.InsufficientBankSupply, ex.ErrorCode);
        Assert.Equal(19, bank.GetRawCount(ResourceType.Lua));
    }

    private static (int d1, int d2) SplitDice(int sum)
    {
        int d1 = Math.Clamp(sum / 2, 1, 6);
        int d2 = sum - d1;
        return (d1, d2);
    }

    private static GameState WithScriptedDice(GameState state, int d1, int d2) =>
        new(
            state.GameId,
            state.Seed,
            state.Config,
            state.Board.Clone(),
            state.Bank.Clone(),
            state.Players.Select(p => p.Clone()),
            state.TurnState.Clone(),
            state.HuongUocDeck.Clone(),
            state.ActiveHoiLangs.Select(h => h.Clone()),
            new ScriptedRng([d1, d2]));
}
