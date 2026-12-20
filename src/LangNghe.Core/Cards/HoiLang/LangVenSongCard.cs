using LangNghe.Core.Common;
using LangNghe.Core.Domain;

namespace LangNghe.Core.Cards.HoiLang;

public sealed class LangVenSongCard : HoiLangCard
{
    public LangVenSongCard() : base(HoiLangType.LangVenSong) { }

    public override bool StealAllowed => false;
    public override int Threshold => 3;

    public override int GetMetric(GameState state, Player player) =>
        state.Board.GetPathPiecesOwnedBy(player.Id).Sum(p => p.BoatCountContribution);

    public override Card Clone() => new LangVenSongCard();
}
