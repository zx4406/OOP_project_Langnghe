using LangNghe.Core.Common;
using LangNghe.Core.Engine;
using LangNghe.Core.Messages;

namespace LangNghe.Core.Views;

public sealed record HuongUocHandCardView(
    string InstanceId,
    HuongUocType Type,
    string CardKey,
    bool DrawnThisTurn,
    bool IsHiddenVp,
    bool IsRevealed);

public sealed record PrivateHandView(
    IReadOnlyDictionary<ResourceType, int> Raw,
    int CaFresh,
    int CaSpoiling,
    IReadOnlyDictionary<GoodsType, int> Goods,
    IReadOnlyList<HuongUocHandCardView> HuongUocCards,
    VpBreakdown FullVpBreakdown);

/// <summary>
/// Filtered player-specific perspective of a match (GDD Section 14.4 & 16.2).
/// Bots and web clients interact exclusively through PlayerView, never the raw GameState.
/// </summary>
public sealed record PlayerView(
    string ViewerPlayerId,
    PublicGameState PublicState,
    PrivateHandView MyHand,
    IReadOnlyList<GameAction> LegalActions,
    LegalActionSummary LegalSummary,
    int RequiredDiscardCount,
    int ChoPhienMarketTradesLeft,
    bool HuongUocPlayedThisTurn = false);
