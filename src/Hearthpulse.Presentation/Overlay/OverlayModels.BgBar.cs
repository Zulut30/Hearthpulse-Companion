using Hearthpulse.Core;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// A tribe medallion on the Battlegrounds bar: a tribe of this lobby (<see cref="Guessed"/> while only the tavern has
/// shown it) or, with <see cref="Missing"/>, a tribe of this season's pool the lobby does not have.
/// </summary>
public sealed record BarTribe(string Key, bool Missing, bool Guessed) : IImmutableView;

/// <summary>
/// One section of the "bg-timewarp-pool" list: the cards for the player's board, the ranked rest, "Not enough data", or
/// (without the pool's numbers) one tribe's cards. The player folds it to its header.
/// </summary>
/// <param name="Key">"fit", "rest", "few", or "tribe:" and the tribe key (empty for cards without a tribe).</param>
/// <param name="Title">"For your board", "Other cards", "All cards", "Not enough data", or the tribe's plural.</param>
/// <param name="Tribe">The tribe whose glyph leads the header (the board's for "fit"); empty for none.</param>
/// <param name="Expanded">The rows show; else only the header with its count.</param>
/// <param name="Name">The header button's name: the title, the number of cards and whether it is open.</param>
public sealed record TimewarpGroup(string Key, string Title, string Tribe, bool Expanded, string Name, IReadOnlyList<TimewarpRow> Rows) : IImmutableView
{
    /// <summary>Chevron down when open, right when folded.</summary>
    public string Glyph => Expanded ? "\U000F0140" : "\U000F0142";

    public int Count => Rows.Count;

    public bool HasTribe => Tribe.Length > 0;
}

/// <summary>
/// One Timewarped card in the "bg-timewarp-pool" list, with the pool's numbers for the player's board.
/// </summary>
/// <param name="Name">The card's name as the game shows it.</param>
/// <param name="Letter">S, A, B, C or D; empty below the pool's thresholds or without numbers.</param>
/// <param name="Medal">What the medal says in words: the mean place, or "not enough data" without a letter.</param>
/// <param name="Place">The mean final place ("3.62"); a dash under "Not enough data", empty without the pool's numbers.</param>
/// <param name="Graded">The pool's numbers are in: the row has a medal (a dash without a letter).</param>
/// <param name="Rough">The place's interval is too wide to rank by: medal and place are dimmed.</param>
/// <param name="Mark">"all boards" when the numbers are of every board, the player's tribe having none; else empty.</param>
/// <param name="Tribe">The card's first tribe (a tribe key or ALL) in a ranked section; empty for a card without one and in a tribe's section.</param>
/// <param name="InShop">The card is in the open offer of the Timewarped tavern.</param>
/// <param name="Caption">The enlarged card's caption: in the tavern now, then the numbers or "not enough data".</param>
public sealed record TimewarpRow(
    string CardId, string Name, string Letter, string Medal, string Place, bool Graded, bool Rough,
    string Mark, string Tribe, bool InShop, string Caption) : IImmutableView
{
    public bool HasMark => Mark.Length > 0;

    public bool HasLetter => Letter.Length > 0;

    public bool HasTribe => Tribe.Length > 0;
}
