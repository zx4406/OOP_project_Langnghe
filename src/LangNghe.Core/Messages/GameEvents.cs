using LangNghe.Core.Common;

namespace LangNghe.Core.Messages;

public sealed record GameEvent(
    long Sequence,
    int TurnNumber,
    EventCode Code,
    EventVisibility Visibility,
    string? ActorPlayerId,
    string? TargetPlayerId,
    IReadOnlyDictionary<string, string> PublicPayload,
    IReadOnlyDictionary<string, string>? PrivatePayload = null);

public sealed record ActionResult(
    bool Succeeded,
    IReadOnlyList<GameEvent> Events,
    ErrorCode? ErrorCode = null,
    string? ErrorMessage = null);
