using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Tests.TestDoubles;
using Xunit;

namespace LangNghe.Core.Tests;

public sealed class ClanRulesTests
{
    [Fact]
    public void LyTruong_HoiLangAwarded_Grants3VictoryPointsInsteadOf2()
    {
        // Arrange
        var engine = new GameEngine();
        IReadOnlyList<PlayerSetupInfo> players = TestGameFactory.CreateFourPlayers(
            p1: ClanId.LyTruong, p2: ClanId.ThuongLai, p3: ClanId.ThoCa, p4: ClanId.ChaiLuoi);
        GameState state = TestGameFactory.CreateCustomPlayState(
            TurnPhase.BuildAndAction,
            activeHoiLangTypes: [HoiLangType.DaiPhu, HoiLangType.GiuDe],
            playerInfos: players);

        Player lyTruong = state.Players.Single(p => p.Clan.Id == ClanId.LyTruong);
        Player thuongLai = state.Players.Single(p => p.Clan.Id == ClanId.ThuongLai);

        // Give LyTruong 1 of each luxury good -> achieves DaiPhu (+3 VP for LyTruong, plus +1 VP for 3 goods)
        TestGameFactory.GrantGoodsFromBank(state, lyTruong, GoodsType.LuaSilk, 1);
        TestGameFactory.GrantGoodsFromBank(state, lyTruong, GoodsType.GomMen, 1);
        TestGameFactory.GrantGoodsFromBank(state, lyTruong, GoodsType.Mam, 1);

        // Give ThuongLai 3 dikes -> achieves GiuDe (+2 VP for non-LyTruong)
        for (int i = 0; i < 3; i++) thuongLai.RecordDikeBuilt();

        // Act
        engine.Scoring.EvaluateHoiLangs(state);
        VpBreakdown lyVp = engine.Scoring.CalculateVp(state, lyTruong);
        VpBreakdown tlVp = engine.Scoring.CalculateVp(state, thuongLai);

        // Assert
        Assert.Equal(3, lyVp.HoiLangVp);
        Assert.Equal(2, tlVp.HoiLangVp);
    }

    [Fact]
    public void ThuongLai_TradesAt3To1InMarket_AndGets3ChoPhienMarketTrades()
    {
        // Arrange
        var engine = new GameEngine();
        IReadOnlyList<PlayerSetupInfo> players = TestGameFactory.CreateFourPlayers(
            p1: ClanId.ThuongLai, p2: ClanId.LyTruong, p3: ClanId.ThoCa, p4: ClanId.ChaiLuoi);
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.Trade, playerInfos: players);

        // Ensure current player is ThuongLai
        int tlIdx = state.GetPlayerIndex("P1");
        state.TurnState.SetCurrentPlayerIndex(tlIdx);
        Player thuongLai = state.GetCurrentPlayer();
        TestGameFactory.GrantRawFromBank(state, thuongLai, ResourceType.Lua, 3);
        int treBefore = thuongLai.Hand.GetRaw(ResourceType.Tre);

        // Act: 3:1 Market trade
        ActionResult marketResult = engine.Apply(state, new BankTradeAction(thuongLai.Id, ResourceType.Lua, ResourceType.Tre));

        // Assert 3:1 ratio
        Assert.True(marketResult.Succeeded);
        Assert.Equal(treBefore + 1, thuongLai.Hand.GetRaw(ResourceType.Tre));
        Assert.Equal("3", marketResult.Events.Single(e => e.Code == EventCode.BankTraded).PublicPayload["giveAmount"]);

        // Act: Verify ChoPhien max trades = 3 for ThuongLai vs 2 for LyTruong
        Player lyTruong = state.GetPlayer("P2");
        Assert.Equal(3, Core.Engine.Handlers.ChoPhienHandler.GetMaxMarketTrades(state, thuongLai));
        Assert.Equal(2, Core.Engine.Handlers.ChoPhienHandler.GetMaxMarketTrades(state, lyTruong));
    }

    [Fact]
    public void ThoCa_BuildsXuongNgheFor1TreAnd1ToWithoutGom_WhileOtherClansRequireGom()
    {
        // Arrange
        var engine = new GameEngine();
        IReadOnlyList<PlayerSetupInfo> players = TestGameFactory.CreateFourPlayers(
            p1: ClanId.ThoCa, p2: ClanId.LyTruong, p3: ClanId.ThuongLai, p4: ClanId.ChaiLuoi);
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.BuildAndAction, playerInfos: players);

        int thoCaIdx = state.GetPlayerIndex("P1");
        state.TurnState.SetCurrentPlayerIndex(thoCaIdx);
        Player thoCa = state.GetCurrentPlayer();

        // Clear existing hand into bank and grant ONLY 1 Tre + 1 To (0 Gom)
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            int cur = thoCa.Hand.GetRaw(res);
            if (cur > 0) thoCa.PayRaw(res, cur, state.Bank);
        }

        TestGameFactory.GrantRawFromBank(state, thoCa, ResourceType.Tre, 1);
        TestGameFactory.GrantRawFromBank(state, thoCa, ResourceType.To, 1);
        string thoCaVertex = state.Board.GetBuildingsOwnedBy(thoCa.Id).First().VertexId;

        // Act: ThoCa attaches XuongNghe with 0 Gom
        ActionResult thoCaResult = engine.Apply(state, new AttachXuongNgheAction(thoCa.Id, thoCaVertex));

        // Now test LyTruong with the exact same 1 Tre + 1 To (0 Gom) -> must fail!
        int lyIdx = state.GetPlayerIndex("P2");
        state.TurnState.SetCurrentPlayerIndex(lyIdx);
        Player ly = state.GetCurrentPlayer();
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            int cur = ly.Hand.GetRaw(res);
            if (cur > 0) ly.PayRaw(res, cur, state.Bank);
        }

        TestGameFactory.GrantRawFromBank(state, ly, ResourceType.Tre, 1);
        TestGameFactory.GrantRawFromBank(state, ly, ResourceType.To, 1);
        string lyVertex = state.Board.GetBuildingsOwnedBy(ly.Id).First().VertexId;

        // Assert
        Assert.True(thoCaResult.Succeeded);
        Assert.True(state.Board.Buildings[thoCaVertex].HasXuongNghe);
        Assert.Equal(0, thoCa.Hand.CountRaw());

        InvalidMoveException lyEx = Assert.Throws<InvalidMoveException>(() =>
            engine.Apply(state, new AttachXuongNgheAction(ly.Id, lyVertex)));
        Assert.Equal(ErrorCode.InsufficientResources, lyEx.ErrorCode);
    }

    [Fact]
    public void ChaiLuoi_CaNeverSpoilsAtEndOfTurn_AndCaIsImmuneToRoll7Discard()
    {
        // Arrange
        var engine = new GameEngine();
        IReadOnlyList<PlayerSetupInfo> players = TestGameFactory.CreateFourPlayers(
            p1: ClanId.ChaiLuoi, p2: ClanId.LyTruong, p3: ClanId.ThoCa, p4: ClanId.ThuongLai);
        GameState state = TestGameFactory.CreateCustomPlayState(
            TurnPhase.BuildAndAction,
            playerInfos: players,
            scriptedRng: new ScriptedRng([3, 4])); // roll 7 next turn

        int clIdx = state.GetPlayerIndex("P1");
        state.TurnState.SetCurrentPlayerIndex(clIdx);
        Player chaiLuoi = state.GetCurrentPlayer();

        // Clear hand, give 8 Ca + 2 Lua = 10 cards total (>7)
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            int cur = chaiLuoi.Hand.GetRaw(res);
            if (cur > 0) chaiLuoi.PayRaw(res, cur, state.Bank);
        }

        TestGameFactory.GrantRawFromBank(state, chaiLuoi, ResourceType.Ca, 8);
        TestGameFactory.GrantRawFromBank(state, chaiLuoi, ResourceType.Lua, 2);

        // Act 1: End turn -> fish should NOT become spoiling or disappear
        engine.Apply(state, new EndPhaseAction(chaiLuoi.Id));

        // Assert 1: All 8 Ca stay fresh
        Assert.Equal(8, chaiLuoi.Hand.CaFresh);
        Assert.Equal(0, chaiLuoi.Hand.CaSpoiling);

        // Act 2: Next player rolls 7 -> ChaiLuoi has 10 cards (half = 5), but only 2 non-Ca cards exist -> capped at 2!
        Player nextRoller = state.GetCurrentPlayer();
        engine.Apply(state, new RollDiceAction(nextRoller.Id));

        Assert.Equal(TurnPhase.NuocLonDiscard, state.TurnState.Phase);
        Assert.Contains(chaiLuoi.Id, state.TurnState.PendingPlayers);

        // Attempting to discard Ca must throw ChaiLuoiCannotDiscardCa
        InvalidMoveException caDiscardEx = Assert.Throws<InvalidMoveException>(() =>
            engine.Apply(state, new DiscardCardsAction(chaiLuoi.Id, new Dictionary<ResourceType, int>
            {
                [ResourceType.Ca] = 1,
                [ResourceType.Lua] = 1
            })));
        Assert.Equal(ErrorCode.ChaiLuoiCannotDiscardCa, caDiscardEx.ErrorCode);

        // Discarding the 2 Lua succeeds and preserves all 8 Ca
        ActionResult validDiscard = engine.Apply(state, new DiscardCardsAction(chaiLuoi.Id, new Dictionary<ResourceType, int>
        {
            [ResourceType.Lua] = 2
        }));

        Assert.True(validDiscard.Succeeded);
        Assert.Equal(8, chaiLuoi.Hand.GetRaw(ResourceType.Ca));
        Assert.Equal(0, chaiLuoi.Hand.GetRaw(ResourceType.Lua));
    }

    [Fact]
    public void TamTang_CraftingLuaSilk_GrantsBonus1ToFromBank()
    {
        // Arrange
        var engine = new GameEngine();
        IReadOnlyList<PlayerSetupInfo> players = TestGameFactory.CreateFourPlayers(
            p1: ClanId.TamTang, p2: ClanId.LyTruong, p3: ClanId.ThoCa, p4: ClanId.ThuongLai);
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.BuildAndAction, playerInfos: players);

        int ttIdx = state.GetPlayerIndex("P1");
        state.TurnState.SetCurrentPlayerIndex(ttIdx);
        Player tamTang = state.GetCurrentPlayer();

        // Clear To, grant exactly 2 To + attach workshop
        int existingTo = tamTang.Hand.GetRaw(ResourceType.To);
        if (existingTo > 0) tamTang.PayRaw(ResourceType.To, existingTo, state.Bank);
        TestGameFactory.GrantRawFromBank(state, tamTang, ResourceType.To, 2);

        string vertex = state.Board.GetBuildingsOwnedBy(tamTang.Id).First().VertexId;
        state.Board.AttachXuongNghe(vertex, tamTang.Id);

        // Act
        ActionResult result = engine.Apply(state, new CraftGoodsAction(tamTang.Id, vertex, GoodsType.LuaSilk));

        // Assert: Spent 2 To, gained 1 LuaSilk AND +1 bonus To (net 1 To remaining!)
        Assert.True(result.Succeeded);
        Assert.Equal(1, tamTang.Hand.GetGoods(GoodsType.LuaSilk));
        Assert.Equal(1, tamTang.Hand.GetRaw(ResourceType.To));
        Assert.Equal("1", result.Events.Single(e => e.Code == EventCode.GoodsCrafted).PublicPayload["bonusTo"]);
        Assert.Equal(19, TestGameFactory.TotalRawInSystem(state, ResourceType.To));
    }
}
