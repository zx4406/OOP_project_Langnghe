using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Tests.TestDoubles;
using Xunit;

namespace LangNghe.Core.Tests;

public sealed class TradeAndMarketTests
{
    [Fact]
    public void P2PTrade_RejectsFreeGift_AndSwapsCardsAtomicallyWhenAccepted()
    {
        // Arrange
        var engine = new GameEngine();
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.Trade);
        Player active = state.GetCurrentPlayer();
        Player partner = state.Players.First(p => p.Id != active.Id);

        TestGameFactory.GrantRawFromBank(state, active, ResourceType.Lua, 2);
        TestGameFactory.GrantRawFromBank(state, partner, ResourceType.Gom, 2);

        // Act & Assert 1: Free gift (want nothing) throws TradeGiftForbidden
        InvalidMoveException giftEx = Assert.Throws<InvalidMoveException>(() =>
            engine.Apply(state, new ProposeTradeAction(
                active.Id,
                partner.Id,
                GiveRaw: new Dictionary<ResourceType, int> { [ResourceType.Lua] = 1 },
                GiveGoods: new Dictionary<GoodsType, int>(),
                WantRaw: new Dictionary<ResourceType, int>(),
                WantGoods: new Dictionary<GoodsType, int>())));
        Assert.Equal(ErrorCode.TradeGiftForbidden, giftEx.ErrorCode);

        // Act & Assert 2: Non-active player cannot propose in normal Trade phase
        InvalidMoveException notTurnEx = Assert.Throws<InvalidMoveException>(() =>
            engine.Apply(state, new ProposeTradeAction(
                partner.Id,
                active.Id,
                GiveRaw: new Dictionary<ResourceType, int> { [ResourceType.Gom] = 1 },
                GiveGoods: new Dictionary<GoodsType, int>(),
                WantRaw: new Dictionary<ResourceType, int> { [ResourceType.Lua] = 1 },
                WantGoods: new Dictionary<GoodsType, int>())));
        Assert.Equal(ErrorCode.NotYourTurn, notTurnEx.ErrorCode);

        // Act 3: Active proposes 1 Lua for 1 Gom, partner accepts
        int activeLuaBefore = active.Hand.GetRaw(ResourceType.Lua);
        int activeGomBefore = active.Hand.GetRaw(ResourceType.Gom);
        int partnerLuaBefore = partner.Hand.GetRaw(ResourceType.Lua);
        int partnerGomBefore = partner.Hand.GetRaw(ResourceType.Gom);

        ActionResult propRes = engine.Apply(state, new ProposeTradeAction(
            active.Id,
            partner.Id,
            GiveRaw: new Dictionary<ResourceType, int> { [ResourceType.Lua] = 1 },
            GiveGoods: new Dictionary<GoodsType, int>(),
            WantRaw: new Dictionary<ResourceType, int> { [ResourceType.Gom] = 1 },
            WantGoods: new Dictionary<GoodsType, int>()));
        string offerId = propRes.Events.Single(e => e.Code == EventCode.TradeProposed).PublicPayload["offerId"];

        ActionResult acceptRes = engine.Apply(state, new RespondTradeAction(partner.Id, offerId, Accept: true));

        // Assert 3
        Assert.True(acceptRes.Succeeded);
        Assert.Equal(activeLuaBefore - 1, active.Hand.GetRaw(ResourceType.Lua));
        Assert.Equal(activeGomBefore + 1, active.Hand.GetRaw(ResourceType.Gom));
        Assert.Equal(partnerLuaBefore + 1, partner.Hand.GetRaw(ResourceType.Lua));
        Assert.Equal(partnerGomBefore - 1, partner.Hand.GetRaw(ResourceType.Gom));
    }

    [Fact]
    public void MarketRatio_Default4To1_ChoLang3To1_AndChoLangPlusThuongLaiDoesNotStack()
    {
        // Arrange
        var engine = new GameEngine();
        IReadOnlyList<PlayerSetupInfo> players = TestGameFactory.CreateFourPlayers(
            p1: ClanId.LyTruong, p2: ClanId.ThuongLai, p3: ClanId.ThoCa, p4: ClanId.ChaiLuoi);
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.Trade, playerInfos: players);

        Player lyTruong = state.GetPlayer("P1");
        Player thuongLai = state.GetPlayer("P2");

        // Act 1: Default ratio without ChoLang = 4:1
        state.TurnState.SetCurrentPlayerIndex(state.GetPlayerIndex(lyTruong.Id));
        TestGameFactory.GrantRawFromBank(state, lyTruong, ResourceType.Tre, 4);
        ActionResult defaultTrade = engine.Apply(state, new BankTradeAction(lyTruong.Id, ResourceType.Tre, ResourceType.Gom));
        Assert.Equal("4", defaultTrade.Events.Single(e => e.Code == EventCode.BankTraded).PublicPayload["giveAmount"]);

        // Act 2: Upgrade LyTruong's Nha to Dinh(ChoLang) => 3:1
        string lyVertex = state.Board.GetBuildingsOwnedBy(lyTruong.Id).First().VertexId;
        state.Board.UpgradeToDinh(lyVertex, lyTruong.Id, DinhBenefit.ChoLang);
        TestGameFactory.GrantRawFromBank(state, lyTruong, ResourceType.Tre, 3);
        ActionResult choLangTrade = engine.Apply(state, new BankTradeAction(lyTruong.Id, ResourceType.Tre, ResourceType.Gom));
        Assert.Equal("3", choLangTrade.Events.Single(e => e.Code == EventCode.BankTraded).PublicPayload["giveAmount"]);

        // Act 3: Give ThuongLai Dinh(ChoLang) too => MUST stay 3:1 (non-stacking per GDD 6.1)
        state.TurnState.SetCurrentPlayerIndex(state.GetPlayerIndex(thuongLai.Id));
        string tlVertex = state.Board.GetBuildingsOwnedBy(thuongLai.Id).First().VertexId;
        state.Board.UpgradeToDinh(tlVertex, thuongLai.Id, DinhBenefit.ChoLang);
        TestGameFactory.GrantRawFromBank(state, thuongLai, ResourceType.Lua, 3);
        ActionResult nonStackedTrade = engine.Apply(state, new BankTradeAction(thuongLai.Id, ResourceType.Lua, ResourceType.To));

        // Assert
        Assert.Equal("3", nonStackedTrade.Events.Single(e => e.Code == EventCode.BankTraded).PublicPayload["giveAmount"]);
        Assert.Equal(3, thuongLai.Clan.GetMarketTradeRatio(state.Config, true));
    }

    [Fact]
    public void LuxuryGoods_Trade1For3RawAtMarket_AndSubstitute1For2RawWhenBuilding()
    {
        // Arrange
        var engine = new GameEngine();
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.Trade);
        Player active = state.GetCurrentPlayer();
        TestGameFactory.GrantGoodsFromBank(state, active, GoodsType.GomMen, 2);

        int luaBefore = active.Hand.GetRaw(ResourceType.Lua);
        int toBefore = active.Hand.GetRaw(ResourceType.To);

        // Act 1: Trade 1 GomMen -> 2 Lua + 1 To (total 3 raw)
        ActionResult luxTrade = engine.Apply(state, new LuxuryTradeAction(
            active.Id,
            GoodsType.GomMen,
            new Dictionary<ResourceType, int> { [ResourceType.Lua] = 2, [ResourceType.To] = 1 }));

        Assert.True(luxTrade.Succeeded);
        Assert.Equal(1, active.Hand.GetGoods(GoodsType.GomMen));
        Assert.Equal(luaBefore + 2, active.Hand.GetRaw(ResourceType.Lua));
        Assert.Equal(toBefore + 1, active.Hand.GetRaw(ResourceType.To));

        // Act 2: Move to BuildAndAction, clear raw cards, build Road (cost 1 Tre + 1 Lua = 2 raw) using 1 GomMen!
        engine.Apply(state, new EndPhaseAction(active.Id));
        foreach (ResourceType res in Enum.GetValues<ResourceType>())
        {
            int cur = active.Hand.GetRaw(res);
            if (cur > 0) active.PayRaw(res, cur, state.Bank);
        }

        string legalEdge = TestGameFactory.FindRegularEdgeConnectedToPlayer(state.Board, active.Id);
        ActionResult luxBuild = engine.Apply(state, new BuildRoadAction(
            active.Id,
            legalEdge,
            LuxuryPayment: new Dictionary<GoodsType, int> { [GoodsType.GomMen] = 1 }));

        // Assert
        Assert.True(luxBuild.Succeeded);
        Assert.Equal(0, active.Hand.GetGoods(GoodsType.GomMen));
        Assert.True(state.Board.PathPieces.ContainsKey(legalEdge));
        Assert.Equal(12, TestGameFactory.TotalGoodsInSystem(state, GoodsType.GomMen));
    }

    [Fact]
    public void ChoPhien_TriggersEvery4Rounds_Allows2To1TradesAndFreeTradeThenPreservesTurnOrder()
    {
        // Arrange
        var engine = new GameEngine();
        // Scripted rolls (1+1=2) for 4 full rounds (16 turns) so Bank supply isn't drained before ChoPhien
        int[] rolls = Enumerable.Repeat(1, 40).ToArray();
        IReadOnlyList<PlayerSetupInfo> players = TestGameFactory.CreateFourPlayers(
            p1: ClanId.ThuongLai, p2: ClanId.LyTruong, p3: ClanId.ThoCa, p4: ClanId.ChaiLuoi);
        GameState state = TestGameFactory.CreateCustomPlayState(
            TurnPhase.RollDice,
            playerInfos: players,
            scriptedRng: new ScriptedRng(rolls));

        string firstRoundStarterId = state.GetCurrentPlayer().Id;

        // Act: Play exactly 4 full rounds (16 turns)
        for (int turn = 0; turn < 16; turn++)
        {
            string currId = state.GetCurrentPlayer().Id;
            engine.Apply(state, new RollDiceAction(currId));
            engine.Apply(state, new EndPhaseAction(currId)); // Trade -> BuildAndAction
            engine.Apply(state, new EndPhaseAction(currId)); // BuildAndAction -> next turn (or ChoPhien on 16th)
        }

        // Assert 1: ChoPhienMarket started after 4 rounds, starting with the same player who would go next
        Assert.Equal(TurnPhase.ChoPhienMarket, state.TurnState.Phase);
        Assert.Equal(firstRoundStarterId, state.GetCurrentPlayer().Id);

        // Act 2: Perform 2:1 market trades up to player limit, verify exceeding throws ChoPhienLimitReached
        Player firstMarketPlayer = state.GetCurrentPlayer();
        int maxTrades = firstMarketPlayer.Clan.Id == ClanId.ThuongLai ? 3 : 2;
        TestGameFactory.GrantRawFromBank(state, firstMarketPlayer, ResourceType.Lua, (maxTrades + 1) * 2);

        for (int i = 0; i < maxTrades; i++)
        {
            ActionResult tRes = engine.Apply(state, new ChoPhienMarketTradeAction(firstMarketPlayer.Id, ResourceType.Lua, ResourceType.Tre));
            Assert.True(tRes.Succeeded);
        }

        InvalidMoveException limitEx = Assert.Throws<InvalidMoveException>(() =>
            engine.Apply(state, new ChoPhienMarketTradeAction(firstMarketPlayer.Id, ResourceType.Lua, ResourceType.Tre)));
        Assert.Equal(ErrorCode.ChoPhienLimitReached, limitEx.ErrorCode);

        // Advance all 4 players through ChoPhienMarket into ChoPhienFreeTrade
        for (int i = 0; i < 4; i++)
        {
            engine.Apply(state, new EndPhaseAction(state.GetCurrentPlayer().Id));
        }

        Assert.Equal(TurnPhase.ChoPhienFreeTrade, state.TurnState.Phase);

        // In ChoPhienFreeTrade, ANY active player can propose a trade!
        Player pA = state.Players[1];
        Player pB = state.Players[2];
        TestGameFactory.GrantRawFromBank(state, pA, ResourceType.Gom, 1);
        TestGameFactory.GrantRawFromBank(state, pB, ResourceType.To, 1);
        ActionResult freeProp = engine.Apply(state, new ProposeTradeAction(
            pA.Id, pB.Id,
            new Dictionary<ResourceType, int> { [ResourceType.Gom] = 1 },
            new Dictionary<GoodsType, int>(),
            new Dictionary<ResourceType, int> { [ResourceType.To] = 1 },
            new Dictionary<GoodsType, int>()));
        Assert.True(freeProp.Succeeded);

        // All 4 players end free trade -> resumes RollDice on firstRoundStarterId (turn order unchanged!)
        foreach (Player p in state.Players)
        {
            engine.Apply(state, new EndChoPhienFreeTradeAction(p.Id));
        }

        Assert.Equal(TurnPhase.RollDice, state.TurnState.Phase);
        Assert.Equal(firstRoundStarterId, state.GetCurrentPlayer().Id);
    }
}
