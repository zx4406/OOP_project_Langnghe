using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;
using LangNghe.Core.Tests.TestDoubles;
using Xunit;

namespace LangNghe.Core.Tests;

public sealed class ExtendedEdgeCaseTests
{
    [Fact]
    public void GameSetup_WithPinnedHoiLangs_SelectsExactPinnedCardsAndFillsMissingSlotsWithoutDuplicates()
    {
        // Arrange
        var setup = new GameSetup();
        GameConfig config = GameConfig.CreateDefault();
        IReadOnlyList<PlayerSetupInfo> players =
        [
            new("p1", "An", ClanId.LyTruong),
            new("p2", "Binh", ClanId.ThuongLai),
            new("p3", "Cuong", ClanId.ThoCa)
        ];

        // Act: pin 2 specific HoiLangs, and also test pinning only 1 (2nd filled randomly without duplicate)
        GameState twoPinned = setup.CreateNewGame("pin-2", 4090, config, players,
            pinnedHoiLangs: [HoiLangType.BachNghe, HoiLangType.DoiTuanPhu]);
        GameState onePinned = setup.CreateNewGame("pin-1", 4090, config, players,
            pinnedHoiLangs: [HoiLangType.LangVenSong]);

        // Assert
        Assert.Equal(2, twoPinned.ActiveHoiLangs.Count);
        Assert.Equal(HoiLangType.BachNghe, twoPinned.ActiveHoiLangs[0].Card.Type);
        Assert.Equal(HoiLangType.DoiTuanPhu, twoPinned.ActiveHoiLangs[1].Card.Type);

        Assert.Equal(2, onePinned.ActiveHoiLangs.Count);
        Assert.Equal(HoiLangType.LangVenSong, onePinned.ActiveHoiLangs[0].Card.Type);
        Assert.NotEqual(onePinned.ActiveHoiLangs[0].Card.Type, onePinned.ActiveHoiLangs[1].Card.Type);
    }

    [Fact]
    public void Abandon_DuringRollFirstPlayer_ByAlreadyRolledPlayer_DoesNotDeadlockRemainingPlayers()
    {
        // Arrange: 3-player game in RollFirstPlayer with deterministic dice rolls
        IReadOnlyList<PlayerSetupInfo> players =
        [
            new("P1", "An", ClanId.LyTruong, "#B8332A"),
            new("P2", "Binh", ClanId.ThuongLai, "#245C84"),
            new("P3", "Cuong", ClanId.ThoCa, "#2E7D4F")
        ];
        GameState rawState = TestGameFactory.CreateFreshGame(seed: 2026, players: players);
        var scripted = new ScriptedRng([5, 4, 3, 2, 6, 5]);
        var state = new GameState(
            rawState.GameId,
            rawState.Seed,
            rawState.Config,
            rawState.Board.Clone(),
            rawState.Bank.Clone(),
            rawState.Players.Select(p => p.Clone()),
            rawState.TurnState.Clone(),
            rawState.HuongUocDeck.Clone(),
            rawState.ActiveHoiLangs.Select(h => h.Clone()),
            scripted);
        var engine = new GameEngine();

        // Act: P1 rolls first, then P1 abandons before P2/P3 finish rolling
        engine.Apply(state, new RollFirstPlayerAction("P1"));
        engine.Apply(state, new AbandonAction("P1"));
        engine.Apply(state, new RollFirstPlayerAction("P2"));
        engine.Apply(state, new RollFirstPlayerAction("P3"));

        // Assert: cleanly transitions to Setup with remaining active players (no deadlock!)
        Assert.Equal(TurnPhase.Setup, state.TurnState.Phase);
        Assert.Equal("P3", state.GetCurrentPlayer().Id);
        Assert.True(state.GetPlayer("P1").IsAbandoned);
    }

    [Fact]
    public void Abandon_DuringSetup_StillAwardsSecondHouseStartingResourcesToRemainingPlayers()
    {
        // Arrange: 4-player game advanced to Setup
        GameState state = TestGameFactory.CreateFreshGame(seed: 3030);
        var engine = new GameEngine();
        var gen = new LegalActionGenerator();

        while (state.TurnState.Phase == TurnPhase.RollFirstPlayer)
        {
            string next = state.TurnState.PendingPlayers.OrderBy(id => id, StringComparer.Ordinal).First();
            engine.Apply(state, new RollFirstPlayerAction(next));
        }

        Assert.Equal(TurnPhase.Setup, state.TurnState.Phase);

        // Act: first player completes 1st house+road, then second player abandons before placing
        string firstId = state.GetCurrentPlayer().Id;
        engine.Apply(state, gen.Generate(state, firstId).First(a => a is SetupPlaceNhaAction));
        engine.Apply(state, gen.Generate(state, firstId).First(a => a is SetupPlaceRoadAction));

        string secondId = state.GetCurrentPlayer().Id;
        engine.Apply(state, new AbandonAction(secondId));

        // Complete remaining Setup placements for all non-abandoned players
        for (int guard = 0; guard < 30 && state.TurnState.Phase == TurnPhase.Setup; guard++)
        {
            string cur = state.GetCurrentPlayer().Id;
            IReadOnlyList<GameAction> legal = gen.Generate(state, cur);
            engine.Apply(state, legal[0]);
        }

        // Assert: reached RollDice cleanly and all remaining players have 2 Nha + received starting raw cards
        Assert.Equal(TurnPhase.RollDice, state.TurnState.Phase);
        foreach (Player p in state.Players.Where(p => !p.IsAbandoned))
        {
            Assert.Equal(2, state.Board.GetBuildingsOwnedBy(p.Id).Count());
            Assert.True(p.Hand.GetRawSnapshot().Values.Sum() > 0, $"Player {p.Id} should receive 2nd-house starting resources.");
        }
    }

    [Fact]
    public void WinCondition_NonActivePlayerReaching10VpViaTradeResponse_DoesNotWinOutsideOwnTurn()
    {
        // Arrange: create state directly in Trade phase; bring non-active responder to 9 VP (2 luxury goods + 4 Dinh + 1 hidden VP)
        GameState state = TestGameFactory.CreateCustomPlayState(TurnPhase.Trade);
        var engine = new GameEngine();
        var scoring = new ScoringService();

        Player active = state.GetCurrentPlayer();
        Player responder = state.Players.First(p => p.Id != active.Id);

        // Upgrade responder's existing 2 Nha to Dinh (4 VP) and add 2 more Dinhs (total 4 Dinh = 8 VP)
        foreach (string v in state.Board.GetBuildingsOwnedBy(responder.Id).Select(b => b.VertexId).ToList())
        {
            state.Board.UpgradeToDinh(v, responder.Id, DinhBenefit.ChoLang);
        }

        int added = 0;
        foreach (string v in state.Board.Topology.Vertices.Keys)
        {
            if (added >= 2) break;
            if (state.Board.CanPlaceNha(v, responder.Id, isSetup: true))
            {
                state.Board.PlaceBuilding(new Core.Domain.Structures.Nha(v, responder.Id), isSetup: true);
                state.Board.UpgradeToDinh(v, responder.Id, DinhBenefit.KhoThoc);
                added++;
            }
        }

        // Responder: 4 Dinh (8 VP) + 1 hidden VP card (9 VP) + 2 LuaSilk (still 9 VP; 3rd LuaSilk = +1 VP => 10 VP!)
        responder.Hand.AddHuongUoc(new HuongUocHandEntry("HU_WIN_TEST", new DiemAnCard(HuongUocType.BiaTienSi), 0));
        responder.ReceiveGoods(GoodsType.LuaSilk, 2, state.Bank);
        responder.ReceiveRaw(ResourceType.Lua, 1, state.Bank);
        active.ReceiveGoods(GoodsType.LuaSilk, 1, state.Bank);

        Assert.Equal(9, scoring.CalculateVp(state, responder).TotalVp);

        // Act: active offers 1 LuaSilk for responder's 1 Lua; responder accepts (reaching 10 VP during active's turn!)
        engine.Apply(state, new ProposeTradeAction(
            active.Id,
            responder.Id,
            GiveRaw: new Dictionary<ResourceType, int>(),
            GiveGoods: new Dictionary<GoodsType, int> { [GoodsType.LuaSilk] = 1 },
            WantRaw: new Dictionary<ResourceType, int> { [ResourceType.Lua] = 1 },
            WantGoods: new Dictionary<GoodsType, int>()));
        string offerId = state.TradeOffers.Last().Id;

        engine.Apply(state, new RespondTradeAction(responder.Id, offerId, Accept: true));

        // Assert: responder reaches >= 10 VP (e.g. 10 VP or 12 VP if LangLua HoiLang also triggers),
        // yet game MUST NOT end during active player's turn (GDD §12: win check applies only on own turn)
        int responderVp = scoring.CalculateVp(state, responder).TotalVp;
        Assert.True(responderVp >= state.Config.VictoryPointsToWin, $"Expected responder VP >= {state.Config.VictoryPointsToWin}, got {responderVp}.");
        Assert.NotEqual(TurnPhase.Finished, state.TurnState.Phase);
        Assert.Null(state.WinnerId);
    }
}
