using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Engine;
using LangNghe.Core.Events;
using LangNghe.Core.Messages;
using LangNghe.Core.Tests.TestDoubles;
using Xunit;

namespace LangNghe.Core.Tests;

public sealed class ObserverPatternTests
{
    private sealed class RecordingObserver : IGameEventObserver
    {
        public List<GameEvent> Received { get; } = [];
        public void OnGameEvent(GameEvent gameEvent) => Received.Add(gameEvent);
    }

    private sealed class SelfUnsubscribingObserver : IGameEventObserver
    {
        private readonly IGameEventBus _bus;
        private readonly IGameEventObserver? _peerToDetach;
        public int CallCount { get; private set; }

        public SelfUnsubscribingObserver(IGameEventBus bus, IGameEventObserver? peerToDetach = null)
        {
            _bus = bus;
            _peerToDetach = peerToDetach;
        }

        public void OnGameEvent(GameEvent gameEvent)
        {
            CallCount++;
            _bus.Unsubscribe(this);
            if (_peerToDetach is not null)
            {
                _bus.Unsubscribe(_peerToDetach);
            }
        }
    }

    private sealed class CustomDiceSumAuditObserver : IGameEventObserver
    {
        public List<int> ObservedDiceSums { get; } = [];

        public void OnGameEvent(GameEvent gameEvent)
        {
            if (gameEvent.Code == EventCode.DiceRolled &&
                gameEvent.PublicPayload.TryGetValue("sum", out string? rawSum) &&
                int.TryParse(rawSum, out int sum))
            {
                ObservedDiceSums.Add(sum);
            }
        }
    }

    [Fact]
    public void GameEngine_Apply_PublishesRealDomainEventsToSubscribedObservers()
    {
        // Arrange
        var bus = new GameEventBus();
        var observer = new RecordingObserver();
        bus.Subscribe(observer);

        var engine = new GameEngine(bus);
        GameState state = TestGameFactory.CreateReadyInRollDicePhase(
            engine,
            seed: 4100,
            postSetupRng: new ScriptedRng([4, 2]));
        observer.Received.Clear();

        string currentPlayerId = state.GetCurrentPlayer().Id;

        // Act
        ActionResult result = engine.Apply(state, new RollDiceAction(currentPlayerId));

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(result.Events.Count, observer.Received.Count);
        Assert.Contains(observer.Received, e => e.Code == EventCode.DiceRolled);
    }

    [Fact]
    public void GameEventBus_Unsubscribe_StopsFurtherEventsWithoutNullReferenceException()
    {
        // Arrange
        var bus = new GameEventBus();
        var observerA = new RecordingObserver();
        var observerB = new RecordingObserver();

        bus.Subscribe(observerA);
        bus.Subscribe(observerA); // duplicate subscribe is idempotent
        bus.Subscribe(observerB);
        Assert.Equal(2, bus.ObserverCount);

        var engine = new GameEngine(bus);
        GameState state = TestGameFactory.CreateFreshGame(seed: 4200);

        // Act 1: both receive first roll event
        engine.Apply(state, new RollFirstPlayerAction("P1"));
        Assert.NotEmpty(observerA.Received);
        Assert.Equal(observerA.Received.Count, observerB.Received.Count);

        // Act 2: detach observerA (twice + null-safe check) and trigger another event
        int countBeforeDetach = observerA.Received.Count;
        bus.Unsubscribe(observerA);
        bus.Unsubscribe(observerA);
        bus.Unsubscribe(null!);
        Assert.Equal(1, bus.ObserverCount);

        engine.Apply(state, new RollFirstPlayerAction("P2"));

        // Assert
        Assert.Equal(countBeforeDetach, observerA.Received.Count);
        Assert.True(observerB.Received.Count > countBeforeDetach);
    }

    [Fact]
    public void GameEventBus_MidCallbackUnsubscribe_DoesNotThrowInvalidOperationException()
    {
        // Arrange
        var bus = new GameEventBus();
        var peerObserver = new RecordingObserver();
        var selfDetacher = new SelfUnsubscribingObserver(bus, peerObserver);
        var survivor = new RecordingObserver();

        bus.Subscribe(selfDetacher);
        bus.Subscribe(peerObserver);
        bus.Subscribe(survivor);
        Assert.Equal(3, bus.ObserverCount);

        var ev1 = new GameEvent(1, 1, EventCode.DiceRolled, EventVisibility.Public, "P1", null, new Dictionary<string, string>());
        var ev2 = new GameEvent(2, 1, EventCode.PhaseChanged, EventVisibility.Public, "P1", null, new Dictionary<string, string>());

        // Act
        bus.Publish(ev1);
        bus.Publish(ev2);

        // Assert: selfDetacher ran once, detached itself and peerObserver safely, survivor received both
        Assert.Equal(1, selfDetacher.CallCount);
        Assert.Empty(peerObserver.Received);
        Assert.Equal(2, survivor.Received.Count);
        Assert.Equal(1, bus.ObserverCount);
    }

    [Fact]
    public void GameEventBus_Clear_DetachesAllObserversCleanly()
    {
        // Arrange
        var bus = new GameEventBus();
        var obs1 = new RecordingObserver();
        var obs2 = new RecordingObserver();
        bus.Subscribe(obs1);
        bus.Subscribe(obs2);
        Assert.Equal(2, bus.ObserverCount);

        // Act
        bus.Clear();
        bus.Publish(new GameEvent(1, 1, EventCode.TurnEnded, EventVisibility.Public, "P1", null, new Dictionary<string, string>()));

        // Assert
        Assert.Equal(0, bus.ObserverCount);
        Assert.Empty(obs1.Received);
        Assert.Empty(obs2.Received);
    }

    [Fact]
    public void ObserverPattern_LiveOcpCustomObserver_ExtendsGameEngineWithoutModifyingEngineCode()
    {
        // Arrange: custom observer attached at runtime with zero edits to GameEngine
        var bus = new GameEventBus();
        var customAudit = new CustomDiceSumAuditObserver();
        bus.Subscribe(customAudit);

        var engine = new GameEngine(bus);
        GameState state = TestGameFactory.CreateReadyInRollDicePhase(
            engine,
            seed: 4300,
            postSetupRng: new ScriptedRng([5, 4]));

        // Act
        engine.Apply(state, new RollDiceAction(state.GetCurrentPlayer().Id));

        // Assert
        Assert.Single(customAudit.ObservedDiceSums);
        Assert.Equal(9, customAudit.ObservedDiceSums[0]);
    }
}
