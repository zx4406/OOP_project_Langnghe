using LangNghe.Core.Algorithms;
using LangNghe.Core.Common;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Cards.HoiLang;

public sealed class DuongLangDaiNhatCard : HoiLangCard
{
    private static readonly LongestChainCalculator Calculator = new();

    public DuongLangDaiNhatCard() : base(HoiLangType.DuongLangDaiNhat) { }

    public override bool StealAllowed => true;
    public override int Threshold => 5;

    public override int GetMetric(GameState state, Player player) =>
        Calculator.CalculateForPlayer(state.Board, player.Id);

    public override bool IsAchieved(GameState state, Player player) =>
        !player.IsAbandoned && GetMetric(state, player) >= state.Config.MinLongestChainForHoiLang;

    public override string FormatProgress(GameState state, Player player) =>
        $"{GetMetric(state, player)}/{state.Config.MinLongestChainForHoiLang}";

    public override Card Clone() => new DuongLangDaiNhatCard();
}
