using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Messages;

namespace LangNghe.Server.Dtos;

public sealed record GameEventDto(
    string Id,
    int Turn,
    string Timestamp,
    string EventCode,
    string? ActorId,
    string? ActorName,
    string? ActorColor,
    string Category,
    string Message,
    IReadOnlyDictionary<string, string> Payload);

public sealed record ServerErrorDto(
    string Code,
    string Message);

public static class GameEventMapper
{
    public static GameEventDto ToDto(GameEvent ev, GameState state, DateTimeOffset timestamp)
    {
        Player? actor = !string.IsNullOrWhiteSpace(ev.ActorPlayerId)
            ? state.Players.FirstOrDefault(p => p.Id == ev.ActorPlayerId)
            : null;

        var payload = new Dictionary<string, string>(ev.PublicPayload, StringComparer.Ordinal);
        if (ev.PrivatePayload is not null)
        {
            foreach ((string key, string value) in ev.PrivatePayload)
            {
                payload[key] = value;
            }
        }

        string category = MapCategory(ev.Code);
        int hoiLangVp = 2 + (actor?.Clan.GetHoiLangVictoryPointBonus() ?? 0);
        string message = FormatMessage(ev, actor?.Name ?? "Hệ thống", payload, hoiLangVp);

        return new GameEventDto(
            Id: $"ev-{ev.Sequence}",
            Turn: ev.TurnNumber,
            Timestamp: timestamp.ToLocalTime().ToString("HH:mm:ss"),
            EventCode: ev.Code.ToString(),
            ActorId: ev.ActorPlayerId,
            ActorName: actor?.Name,
            ActorColor: actor?.Color,
            Category: category,
            Message: message,
            Payload: payload);
    }

    public static GameLogEntryDto ToLogEntry(GameEventDto dto) => new(
        Id: dto.Id,
        Turn: dto.Turn,
        Timestamp: dto.Timestamp,
        EventCode: dto.EventCode,
        Category: dto.Category,
        ActorName: dto.ActorName,
        ActorColor: dto.ActorColor,
        Message: dto.Message);

    public static string MapCategory(EventCode code) => code switch
    {
        EventCode.FirstPlayerRolled or EventCode.FirstPlayerSelected or EventCode.DiceRolled or EventCode.ResourcesProduced or EventCode.BankShortage => "dice",
        EventCode.NuocLonTriggered or EventCode.CardsDiscarded or EventCode.NuocLonMoved or EventCode.AlluvialBonusGranted or EventCode.DikeBuilt => "flood",
        EventCode.TradeProposed or EventCode.TradeAccepted or EventCode.TradeDeclined or EventCode.TradeCancelled or EventCode.BankTraded or EventCode.LuxuryTraded => "trade",
        EventCode.ChoPhienStarted or EventCode.ChoPhienMarketTraded or EventCode.ChoPhienFreeTradeStarted or EventCode.ChoPhienEnded => "chophien",
        EventCode.HuongUocBought or EventCode.HuongUocPlayed or EventCode.HoiLangAwarded or EventCode.HoiLangStolen or EventCode.HoiLangReturned => "card",
        EventCode.SetupNhaPlaced or EventCode.SetupRoadPlaced or EventCode.RoadBuilt or EventCode.BoatBuilt or EventCode.NhaBuilt or EventCode.DinhUpgraded or EventCode.XuongNgheAttached or EventCode.GoodsCrafted => "build",
        _ => "system"
    };

    private static string FormatMessage(GameEvent ev, string actorName, IReadOnlyDictionary<string, string> payload, int hoiLangVp) =>
        ev.Code switch
        {
            EventCode.GameStarted => "Ván đấu Làng Nghề đã bắt đầu!",
            EventCode.FirstPlayerRolled => $"{actorName} tung xúc xắc chọn người đi đầu: {payload.GetValueOrDefault("sum", "?")}.",
            EventCode.FirstPlayerSelected => $"{actorName} đi đầu tiên (tổng {payload.GetValueOrDefault("winningRoll", payload.GetValueOrDefault("sum", "?"))}).",
            EventCode.SetupNhaPlaced => $"{actorName} lập Nhà khởi đầu tại {payload.GetValueOrDefault("vertexId", "")}.",
            EventCode.SetupRoadPlaced => $"{actorName} mở Đường khởi đầu tại {payload.GetValueOrDefault("edgeId", "")}.",
            EventCode.SetupResourcesGranted => $"{actorName} nhận tài nguyên khởi đầu từ Nhà thứ hai.",
            EventCode.DiceRolled => $"{actorName} tung xúc xắc ra {payload.GetValueOrDefault("die1", "?")} + {payload.GetValueOrDefault("die2", "?")} = {payload.GetValueOrDefault("sum", "?")}.",
            EventCode.ResourcesProduced => FormatResourcesProduced(actorName, payload),
            EventCode.BankShortage => $"Ngân hàng thiếu {payload.GetValueOrDefault("resource", "tài nguyên")} khi chia sản xuất.",
            EventCode.NuocLonTriggered => "Nước lớn tràn về! Người giữ quá giới hạn phải bỏ một nửa số thẻ.",
            EventCode.CardsDiscarded => $"{actorName} đã bỏ {payload.GetValueOrDefault("count", "0")} thẻ bị ướt.",
            EventCode.NuocLonMoved => $"{actorName} dời Nước lớn sang ô {payload.GetValueOrDefault("tileId", "")}.",
            EventCode.AlluvialBonusGranted => $"{actorName} nhận 1 thẻ Phù sa ({payload.GetValueOrDefault("resource", "")}).",
            EventCode.TradeProposed => $"{actorName} gửi lời đề nghị giao dịch.",
            EventCode.TradeAccepted => $"{actorName} chấp nhận giao dịch.",
            EventCode.TradeDeclined => $"{actorName} từ chối giao dịch.",
            EventCode.TradeCancelled => "Đề nghị giao dịch đã được hủy.",
            EventCode.BankTraded => $"{actorName} đổi Chợ lấy {payload.GetValueOrDefault("receive", "")}.",
            EventCode.LuxuryTraded => $"{actorName} bán hàng quý {payload.GetValueOrDefault("giveGoods", payload.GetValueOrDefault("goods", ""))} tại Chợ.",
            EventCode.ChoPhienStarted => "Họp Chợ Phiên định kỳ! Đổi chợ 2:1 và giao dịch tự do.",
            EventCode.ChoPhienMarketTraded => $"{actorName} đổi Chợ phiên 2:1 lấy {payload.GetValueOrDefault("receive", "")}.",
            EventCode.ChoPhienFreeTradeStarted => "Bắt đầu phiên giao dịch tự do Chợ phiên (2 phút).",
            EventCode.ChoPhienEnded => "Chợ phiên kết thúc, trở lại lượt chơi bình thường.",
            EventCode.RoadBuilt => $"{actorName} xây Đường mới tại {payload.GetValueOrDefault("edgeId", "")}.",
            EventCode.BoatBuilt => $"{actorName} đóng Thuyền mới trên sông ({payload.GetValueOrDefault("edgeId", "")}).",
            EventCode.NhaBuilt => $"{actorName} xây Nhà mới tại {payload.GetValueOrDefault("vertexId", "")}.",
            EventCode.DinhUpgraded => $"{actorName} nâng cấp Đình làng ({payload.GetValueOrDefault("benefit", "")}).",
            EventCode.XuongNgheAttached => $"{actorName} mở Xưởng nghề tại {payload.GetValueOrDefault("vertexId", "")}.",
            EventCode.GoodsCrafted => $"{actorName} chế biến thành công 1 {payload.GetValueOrDefault("goods", "Hàng quý")}.",
            EventCode.DikeBuilt => $"{actorName} đắp Đê bảo vệ ô {payload.GetValueOrDefault("tileId", "")}.",
            EventCode.HuongUocBought => FormatHuongUocBought(actorName, payload),
            EventCode.HuongUocPlayed => $"{actorName} chơi thẻ Hương ước {payload.GetValueOrDefault("card", "")}.",
            EventCode.FishSpoiled => $"{actorName} bị ươn mất {payload.GetValueOrDefault("count", "0")} thẻ Cá cuối lượt.",
            EventCode.HoiLangAwarded => $"{actorName} giành được thẻ Hội làng {payload.GetValueOrDefault("hoiLang", "")} (+{hoiLangVp} điểm)!",
            EventCode.HoiLangStolen => $"{actorName} vượt mặt cướp thẻ Hội làng {payload.GetValueOrDefault("hoiLang", "")}!",
            EventCode.HoiLangReturned => $"Thẻ Hội làng {payload.GetValueOrDefault("hoiLang", "")} trả lại giữa bàn.",
            EventCode.PhaseChanged => $"Chuyển sang pha {payload.GetValueOrDefault("phase", "")}.",
            EventCode.TurnEnded => $"{actorName} kết thúc lượt.",
            EventCode.PlayerAway => $"{actorName} tạm vắng mặt.",
            EventCode.PlayerReturned => $"{actorName} đã quay lại bàn chơi.",
            EventCode.PlayerAbandoned => $"{actorName} bỏ cuộc — làng trở thành Làng bỏ hoang.",
            EventCode.PhaseTimedOut => $"Hết giờ pha {payload.GetValueOrDefault("phase", "")} — hệ thống tự động xử lý.",
            EventCode.GameWon => $"{actorName} đạt {payload.GetValueOrDefault("totalVp", "10")} điểm danh tiếng và giành chiến thắng!",
            _ => $"{actorName}: {ev.Code}"
        };

    private static string FormatResourcesProduced(string actorName, IReadOnlyDictionary<string, string> payload)
    {
        if (payload.TryGetValue("resources", out string? resList) && !string.IsNullOrWhiteSpace(resList))
        {
            return $"{actorName} nhận tài nguyên ({resList}).";
        }

        if (payload.TryGetValue("count", out string? count) && !string.IsNullOrWhiteSpace(count))
        {
            return payload.TryGetValue("roll", out string? roll) && !string.IsNullOrWhiteSpace(roll)
                ? $"{actorName} thu hoạch {count} tài nguyên (xúc xắc {roll})."
                : $"{actorName} thu hoạch {count} tài nguyên.";
        }

        string detail = payload.GetValueOrDefault("resource", payload.GetValueOrDefault("granted", ""));
        return string.IsNullOrWhiteSpace(detail)
            ? $"{actorName} thu hoạch tài nguyên."
            : $"{actorName} thu hoạch tài nguyên ({detail}).";
    }

    private static string FormatHuongUocBought(string actorName, IReadOnlyDictionary<string, string> payload)
    {
        if (payload.TryGetValue("cardType", out string? cardType) && !string.IsNullOrWhiteSpace(cardType))
        {
            return $"{actorName} rút thẻ Hương ước ({cardType}).";
        }

        if (payload.TryGetValue("cards", out string? cards) && !string.IsNullOrWhiteSpace(cards))
        {
            return $"{actorName} rút thẻ Hương ước ({cards}).";
        }

        if (payload.TryGetValue("card", out string? card) && !string.IsNullOrWhiteSpace(card))
        {
            return $"{actorName} rút thẻ Hương ước ({card}).";
        }

        return $"{actorName} rút 1 thẻ Hương ước.";
    }
}
