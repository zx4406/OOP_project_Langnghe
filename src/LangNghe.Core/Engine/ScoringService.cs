using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Engine;

public sealed record VpBreakdown(
    int NhaVp,
    int DinhVp,
    int HoiLangVp,
    int HiddenVp,
    int RevealedHiddenVp,
    int GoodsVp)
{
    public int PublicVp => NhaVp + DinhVp + HoiLangVp + RevealedHiddenVp + GoodsVp;
    public int TotalVp => NhaVp + DinhVp + HoiLangVp + HiddenVp + GoodsVp;
}

/// <summary>
/// Computes all 5 VP sources (Nha, Dinh, HoiLang with LyTruong bonus, Hidden VP cards, Luxury Goods),
/// evaluates HoiLang awards/steals, and enforces the 10 VP win condition & last-player-standing rule.
/// </summary>
public sealed class ScoringService
{
    public VpBreakdown CalculateVp(GameState state, Player player)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(player);

        int nhaVp = 0;
        int dinhVp = 0;
        foreach (Building b in state.Board.GetBuildingsOwnedBy(player.Id))
        {
            if (b.NhaCountContribution > 0)
            {
                nhaVp += b.VictoryPoints;
            }
            else if (b.DinhCountContribution > 0)
            {
                dinhVp += b.VictoryPoints;
            }
        }

        int hoiLangCount = state.ActiveHoiLangs.Count(slot => slot.HolderPlayerId == player.Id);
        int hoiLangVp = hoiLangCount * (2 + player.Clan.GetHoiLangVictoryPointBonus());

        int hiddenVp = 0;
        int revealedHiddenVp = 0;
        foreach (HuongUocHandEntry entry in player.Hand.HuongUocCards)
        {
            if (entry.Card.IsHiddenVpCard)
            {
                hiddenVp += entry.Card.HiddenVictoryPoints;
                if (entry.IsRevealed)
                {
                    revealedHiddenVp += entry.Card.HiddenVictoryPoints;
                }
            }
        }

        int goodsVp = Math.Min(
            state.Config.MaxGoodsVictoryPoints,
            player.Hand.CountGoods() / state.Config.GoodsPerVictoryPoint);

        return new VpBreakdown(nhaVp, dinhVp, hoiLangVp, hiddenVp, revealedHiddenVp, goodsVp);
    }

    public IReadOnlyList<GameEvent> EvaluateHoiLangs(GameState state)
    {
        var events = new List<GameEvent>();
        Player currentPlayer = state.GetCurrentPlayer();

        // Check current player first for deterministic tie ordering on simultaneous achievement
        var orderedPlayers = new List<Player>(state.Players.Count) { currentPlayer };
        orderedPlayers.AddRange(state.Players.Where(p => p.Id != currentPlayer.Id));

        foreach (HoiLangSlot slot in state.ActiveHoiLangs)
        {
            if (slot.HolderPlayerId is not null)
            {
                Player holder = state.GetPlayer(slot.HolderPlayerId);
                if (holder.IsAbandoned)
                {
                    slot.ClearHolder();
                    events.Add(state.CreateEvent(
                        EventCode.HoiLangReturned,
                        EventVisibility.Public,
                        holder.Id,
                        publicPayload: new Dictionary<string, string>
                        {
                            ["hoiLang"] = slot.Card.Type.ToString(),
                            ["reason"] = "Abandoned"
                        }));
                }
                else if (slot.Card.StealAllowed)
                {
                    int updatedMetric = slot.Card.GetMetric(state, holder);
                    slot.UpdateMetric(updatedMetric);

                    if (!slot.Card.IsAchieved(state, holder))
                    {
                        // Holder dropped below threshold (e.g., chain split by opponent building)
                        string previousHolderId = holder.Id;
                        slot.ClearHolder();
                        events.Add(state.CreateEvent(
                            EventCode.HoiLangReturned,
                            EventVisibility.Public,
                            previousHolderId,
                            publicPayload: new Dictionary<string, string>
                            {
                                ["hoiLang"] = slot.Card.Type.ToString(),
                                ["reason"] = "BelowThreshold"
                            }));
                    }
                }
            }

            if (!slot.Card.StealAllowed)
            {
                if (slot.HolderPlayerId is not null)
                {
                    continue;
                }

                foreach (Player p in orderedPlayers)
                {
                    if (slot.Card.IsAchieved(state, p))
                    {
                        int metric = slot.Card.GetMetric(state, p);
                        slot.AssignTo(p.Id, metric);
                        events.Add(state.CreateEvent(
                            EventCode.HoiLangAwarded,
                            EventVisibility.Public,
                            p.Id,
                            publicPayload: new Dictionary<string, string>
                            {
                                ["hoiLang"] = slot.Card.Type.ToString(),
                                ["metric"] = metric.ToString()
                            }));
                        break;
                    }
                }
            }
            else
            {
                // Stealable HoiLang: must meet threshold and strictly exceed current holder
                Player? bestCandidate = null;
                int bestMetric = slot.HolderPlayerId is null ? 0 : slot.HolderMetric;
                bool tiedForBest = false;

                foreach (Player p in orderedPlayers)
                {
                    if (p.Id == slot.HolderPlayerId || !slot.Card.IsAchieved(state, p))
                    {
                        continue;
                    }

                    int metric = slot.Card.GetMetric(state, p);
                    if (metric > bestMetric)
                    {
                        bestCandidate = p;
                        bestMetric = metric;
                        tiedForBest = false;
                    }
                    else if (metric == bestMetric && bestCandidate is not null)
                    {
                        tiedForBest = true;
                    }
                }

                if (bestCandidate is not null && !tiedForBest)
                {
                    string? previousHolder = slot.HolderPlayerId;
                    slot.AssignTo(bestCandidate.Id, bestMetric);

                    events.Add(state.CreateEvent(
                        previousHolder is null ? EventCode.HoiLangAwarded : EventCode.HoiLangStolen,
                        EventVisibility.Public,
                        bestCandidate.Id,
                        targetPlayerId: previousHolder,
                        publicPayload: new Dictionary<string, string>
                        {
                            ["hoiLang"] = slot.Card.Type.ToString(),
                            ["metric"] = bestMetric.ToString(),
                            ["previousHolderId"] = previousHolder ?? string.Empty
                        }));
                }
            }
        }

        return events;
    }

    public IReadOnlyList<GameEvent> CheckVictory(GameState state)
    {
        if (state.WinnerId is not null)
        {
            return [];
        }

        var events = new List<GameEvent>();

        // Rule 13.2: If only 1 non-abandoned player remains, they win immediately
        List<Player> remainingPlayers = state.Players.Where(p => !p.IsAbandoned).ToList();
        if (remainingPlayers.Count == 1)
        {
            Player lastStanding = remainingPlayers[0];
            RevealHiddenVpCards(lastStanding);
            state.SetWinner(lastStanding.Id);
            VpBreakdown vp = CalculateVp(state, lastStanding);
            events.Add(state.CreateEvent(
                EventCode.GameWon,
                EventVisibility.Public,
                lastStanding.Id,
                publicPayload: new Dictionary<string, string>
                {
                    ["reason"] = "LastPlayerStanding",
                    ["totalVp"] = vp.TotalVp.ToString()
                }));
            return events;
        }

        // Rule 12: First player to reach VictoryPointsToWin (10) on their own turn wins immediately
        if (state.TurnState.Phase is TurnPhase.RollFirstPlayer or TurnPhase.Setup or TurnPhase.Finished)
        {
            return events;
        }

        Player activePlayer = state.GetCurrentPlayer();
        if (!activePlayer.IsAbandoned)
        {
            VpBreakdown breakdown = CalculateVp(state, activePlayer);
            if (breakdown.TotalVp >= state.Config.VictoryPointsToWin)
            {
                RevealHiddenVpCards(activePlayer);
                state.SetWinner(activePlayer.Id);
                events.Add(state.CreateEvent(
                    EventCode.GameWon,
                    EventVisibility.Public,
                    activePlayer.Id,
                    publicPayload: new Dictionary<string, string>
                    {
                        ["reason"] = "VictoryPoints",
                        ["totalVp"] = breakdown.TotalVp.ToString()
                    }));
            }
        }

        return events;
    }

    private static void RevealHiddenVpCards(Player player)
    {
        foreach (HuongUocHandEntry entry in player.Hand.HuongUocCards)
        {
            if (entry.Card.IsHiddenVpCard)
            {
                entry.Reveal();
            }
        }
    }
}
