using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;

namespace LangNghe.Core.Domain;

/// <summary>
/// Rich Domain State Machine tracking turn phase, round counter, snake-draft setup,
/// and concurrent multi-player pending sets with strict transition guards.
/// </summary>
public sealed class TurnState
{
    private static readonly IReadOnlyDictionary<TurnPhase, HashSet<TurnPhase>> AllowedTransitions =
        new Dictionary<TurnPhase, HashSet<TurnPhase>>
        {
            [TurnPhase.RollFirstPlayer] = [TurnPhase.RollFirstPlayer, TurnPhase.Setup, TurnPhase.Finished],
            [TurnPhase.Setup] = [TurnPhase.Setup, TurnPhase.RollDice, TurnPhase.Finished],
            [TurnPhase.RollDice] = [TurnPhase.NuocLonDiscard, TurnPhase.NuocLonMove, TurnPhase.Trade, TurnPhase.ChoPhienMarket, TurnPhase.RollDice, TurnPhase.Finished],
            [TurnPhase.NuocLonDiscard] = [TurnPhase.NuocLonMove, TurnPhase.Finished],
            [TurnPhase.NuocLonMove] = [TurnPhase.Trade, TurnPhase.Finished],
            [TurnPhase.Trade] = [TurnPhase.BuildAndAction, TurnPhase.Finished],
            [TurnPhase.BuildAndAction] = [TurnPhase.RollDice, TurnPhase.ChoPhienMarket, TurnPhase.Finished],
            [TurnPhase.ChoPhienMarket] = [TurnPhase.ChoPhienFreeTrade, TurnPhase.RollDice, TurnPhase.Finished],
            [TurnPhase.ChoPhienFreeTrade] = [TurnPhase.RollDice, TurnPhase.Finished],
            [TurnPhase.Finished] = []
        };

    private readonly HashSet<string> _pendingPlayers;
    private readonly HashSet<string> _completedPlayers;
    private readonly Dictionary<string, int> _firstPlayerRolls;
    private readonly List<string> _firstPlayerContenders;

    public TurnPhase Phase { get; private set; }
    public int Round { get; private set; }
    public int TurnNumber { get; private set; }
    public int CurrentPlayerIndex { get; private set; }
    public int SetupStepIndex { get; private set; }
    public bool ExpectingSetupRoad { get; private set; }
    public string? PendingSetupAnchorVertexId { get; private set; }
    public (int Die1, int Die2)? LastDice { get; private set; }
    public int ChoPhienMarketPlayerIndex { get; private set; }
    public int RoundsCompletedSinceChoPhien { get; private set; }
    public int TurnsCompletedInCurrentRound { get; private set; }
    public int NextTurnPlayerIndexAfterChoPhien { get; private set; }

    public IReadOnlyCollection<string> PendingPlayers => _pendingPlayers;
    public IReadOnlyCollection<string> CompletedPlayers => _completedPlayers;
    public IReadOnlyDictionary<string, int> FirstPlayerRolls => _firstPlayerRolls;
    public IReadOnlyList<string> FirstPlayerContenders => _firstPlayerContenders;

    public TurnState(
        TurnPhase initialPhase,
        IEnumerable<string> initialContenders)
    {
        Phase = initialPhase;
        Round = 0;
        TurnNumber = 0;
        CurrentPlayerIndex = 0;
        SetupStepIndex = 0;
        ExpectingSetupRoad = false;
        PendingSetupAnchorVertexId = null;
        LastDice = null;
        ChoPhienMarketPlayerIndex = 0;
        RoundsCompletedSinceChoPhien = 0;
        TurnsCompletedInCurrentRound = 0;
        NextTurnPlayerIndexAfterChoPhien = 0;

        _pendingPlayers = new HashSet<string>(StringComparer.Ordinal);
        _completedPlayers = new HashSet<string>(StringComparer.Ordinal);
        _firstPlayerRolls = new Dictionary<string, int>(StringComparer.Ordinal);
        _firstPlayerContenders = new List<string>(initialContenders);

        if (initialPhase == TurnPhase.RollFirstPlayer)
        {
            foreach (string id in _firstPlayerContenders)
            {
                _pendingPlayers.Add(id);
            }
        }
    }

    private TurnState(TurnState source)
    {
        Phase = source.Phase;
        Round = source.Round;
        TurnNumber = source.TurnNumber;
        CurrentPlayerIndex = source.CurrentPlayerIndex;
        SetupStepIndex = source.SetupStepIndex;
        ExpectingSetupRoad = source.ExpectingSetupRoad;
        PendingSetupAnchorVertexId = source.PendingSetupAnchorVertexId;
        LastDice = source.LastDice;
        ChoPhienMarketPlayerIndex = source.ChoPhienMarketPlayerIndex;
        RoundsCompletedSinceChoPhien = source.RoundsCompletedSinceChoPhien;
        TurnsCompletedInCurrentRound = source.TurnsCompletedInCurrentRound;
        NextTurnPlayerIndexAfterChoPhien = source.NextTurnPlayerIndexAfterChoPhien;

        _pendingPlayers = new HashSet<string>(source._pendingPlayers, StringComparer.Ordinal);
        _completedPlayers = new HashSet<string>(source._completedPlayers, StringComparer.Ordinal);
        _firstPlayerRolls = new Dictionary<string, int>(source._firstPlayerRolls, StringComparer.Ordinal);
        _firstPlayerContenders = new List<string>(source._firstPlayerContenders);
    }

    public static bool CanTransition(TurnPhase from, TurnPhase to) =>
        AllowedTransitions.TryGetValue(from, out HashSet<TurnPhase>? targets) && targets.Contains(to);

    public void TransitionTo(TurnPhase nextPhase)
    {
        if (!CanTransition(Phase, nextPhase))
        {
            throw new InvalidMoveException(ErrorCode.InvalidPhaseTransition,
                $"Transition from {Phase} to {nextPhase} is forbidden.");
        }

        Phase = nextPhase;
        _pendingPlayers.Clear();
        _completedPlayers.Clear();
    }

    public void SetPendingPlayers(IEnumerable<string> playerIds)
    {
        _pendingPlayers.Clear();
        _completedPlayers.Clear();
        foreach (string id in playerIds)
        {
            _pendingPlayers.Add(id);
        }
    }

    public void MarkCompleted(string playerId)
    {
        _pendingPlayers.Remove(playerId);
        _completedPlayers.Add(playerId);
    }

    public bool IsPhaseReady() => _pendingPlayers.Count == 0;

    public void RecordFirstPlayerRoll(string playerId, int sum)
    {
        _firstPlayerRolls[playerId] = sum;
        MarkCompleted(playerId);
    }

    public void ResetFirstPlayerTieBreak(IEnumerable<string> tiedContenders)
    {
        _firstPlayerContenders.Clear();
        _firstPlayerContenders.AddRange(tiedContenders);
        _firstPlayerRolls.Clear();
        SetPendingPlayers(_firstPlayerContenders);
    }

    public void RemoveFirstPlayerContender(string playerId)
    {
        _pendingPlayers.Remove(playerId);
        _completedPlayers.Remove(playerId);
        _firstPlayerRolls.Remove(playerId);
        _firstPlayerContenders.Remove(playerId);
    }

    public void StartSetup(int firstPlayerIndex)
    {
        CurrentPlayerIndex = firstPlayerIndex;
        SetupStepIndex = 0;
        ExpectingSetupRoad = false;
        PendingSetupAnchorVertexId = null;
        TransitionTo(TurnPhase.Setup);
    }

    public void RecordSetupNhaPlaced(string vertexId)
    {
        PendingSetupAnchorVertexId = vertexId;
        ExpectingSetupRoad = true;
    }

    public void AdvanceSetupStep(int nextPlayerIndex, bool setupFinished)
    {
        ExpectingSetupRoad = false;
        PendingSetupAnchorVertexId = null;
        SetupStepIndex++;
        CurrentPlayerIndex = nextPlayerIndex;

        if (setupFinished)
        {
            Round = 1;
            TurnNumber = 1;
            TurnsCompletedInCurrentRound = 0;
            RoundsCompletedSinceChoPhien = 0;
            TransitionTo(TurnPhase.RollDice);
        }
    }

    public void SetLastDice(int die1, int die2)
    {
        LastDice = (die1, die2);
    }

    public void AdvanceToNextTurn(
        int nextPlayerIndex,
        bool roundCompleted,
        bool triggerChoPhien,
        int choPhienStartIndex,
        int turnsAdvanced = 1,
        int playerCount = 0)
    {
        int step = Math.Max(1, turnsAdvanced);
        int totalTurnsInRound = TurnsCompletedInCurrentRound + step;

        if (roundCompleted)
        {
            Round++;
            TurnsCompletedInCurrentRound = playerCount > 0 ? totalTurnsInRound % playerCount : 0;
            RoundsCompletedSinceChoPhien++;
        }
        else
        {
            TurnsCompletedInCurrentRound = totalTurnsInRound;
        }

        if (triggerChoPhien)
        {
            RoundsCompletedSinceChoPhien = 0;
            NextTurnPlayerIndexAfterChoPhien = nextPlayerIndex;
            ChoPhienMarketPlayerIndex = choPhienStartIndex;
            CurrentPlayerIndex = choPhienStartIndex;
            TransitionTo(TurnPhase.ChoPhienMarket);
        }
        else
        {
            CurrentPlayerIndex = nextPlayerIndex;
            TurnNumber++;
            TransitionTo(TurnPhase.RollDice);
        }
    }

    public void SetChoPhienMarketPlayer(int playerIndex)
    {
        ChoPhienMarketPlayerIndex = playerIndex;
        CurrentPlayerIndex = playerIndex;
    }

    public void ResumeAfterChoPhien()
    {
        CurrentPlayerIndex = NextTurnPlayerIndexAfterChoPhien;
        TurnNumber++;
        TransitionTo(TurnPhase.RollDice);
    }

    public void SetCurrentPlayerIndex(int playerIndex)
    {
        CurrentPlayerIndex = playerIndex;
    }

    public void RestoreState(
        TurnPhase phase,
        int round,
        int turnNumber,
        int currentPlayerIndex,
        int setupStepIndex,
        bool expectingSetupRoad,
        string? pendingSetupAnchorVertexId,
        (int Die1, int Die2)? lastDice,
        int choPhienMarketPlayerIndex,
        int roundsCompletedSinceChoPhien,
        int turnsCompletedInCurrentRound,
        int nextTurnPlayerIndexAfterChoPhien,
        IEnumerable<string> pendingPlayers,
        IEnumerable<string>? completedPlayers = null,
        IReadOnlyDictionary<string, int>? firstPlayerRolls = null,
        IEnumerable<string>? firstPlayerContenders = null)
    {
        Phase = phase;
        Round = Math.Max(0, round);
        TurnNumber = Math.Max(0, turnNumber);
        CurrentPlayerIndex = Math.Max(0, currentPlayerIndex);
        SetupStepIndex = Math.Max(0, setupStepIndex);
        ExpectingSetupRoad = expectingSetupRoad;
        PendingSetupAnchorVertexId = pendingSetupAnchorVertexId;
        LastDice = lastDice;
        ChoPhienMarketPlayerIndex = Math.Max(0, choPhienMarketPlayerIndex);
        RoundsCompletedSinceChoPhien = Math.Max(0, roundsCompletedSinceChoPhien);
        TurnsCompletedInCurrentRound = Math.Max(0, turnsCompletedInCurrentRound);
        NextTurnPlayerIndexAfterChoPhien = Math.Max(0, nextTurnPlayerIndexAfterChoPhien);

        _pendingPlayers.Clear();
        foreach (string id in pendingPlayers)
        {
            _pendingPlayers.Add(id);
        }

        _completedPlayers.Clear();
        if (completedPlayers is not null)
        {
            foreach (string id in completedPlayers)
            {
                _completedPlayers.Add(id);
            }
        }

        _firstPlayerRolls.Clear();
        if (firstPlayerRolls is not null)
        {
            foreach ((string pid, int sum) in firstPlayerRolls)
            {
                _firstPlayerRolls[pid] = sum;
            }
        }

        if (firstPlayerContenders is not null)
        {
            _firstPlayerContenders.Clear();
            _firstPlayerContenders.AddRange(firstPlayerContenders);
        }
    }

    public TurnState Clone() => new(this);
}
