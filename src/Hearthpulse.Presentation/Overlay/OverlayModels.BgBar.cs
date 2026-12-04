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
/// One section of the Timewarped cards: the open offer, the cards for the player's board, the ranked rest, "Few games",
/// or (without the pool's numbers) one tribe's cards. Only "Few games" folds to its header.
/// </summary>
/// <param name="Key">"offer", "fit", "rest", "few", or "tribe:" and the tribe key (empty for cards without a tribe).</param>
/// <param name="Title">"In the tavern now", "For your board", "Other cards", "All cards", "Few games", or the tribe's plural.</param>
/// <param name="Tribe">The tribe whose glyph leads the header (the board's for "fit"); empty for none.</param>
/// <param name="Foldable">The header is a button that folds the rows ("Few games").</param>
/// <param name="Expanded">The rows show; else only the header with its count.</param>
/// <param name="Name">The header's name: the title and the number of cards.</param>
/// <param name="PlaceHeader">"Average place" over the rows' numbers; empty without the pool's numbers.</param>
public sealed record TimewarpGroup(string Key, string Title, string Tribe, bool Foldable, bool Expanded, string Name, string PlaceHeader, IReadOnlyList<TimewarpRow> Rows)
    : IImmutableView
{
    /// <summary>Chevron down when open, right when folded.</summary>
    public string Glyph => Expanded ? "󰅀" : "󰅂";

    public int Count => Rows.Count;

    public bool HasTribe => Tribe.Length > 0;

    public bool HasPlaceHeader => PlaceHeader.Length > 0;
}

/// <summary>One Timewarped card in its section, with the pool's numbers for the player's board.</summary>
/// <param name="Name">The card's name as the game shows it.</param>
/// <param name="Letter">S, A, B, C or D; empty below the pool's thresholds or without numbers.</param>
/// <param name="Medal">What the medal says in words: the mean place, or "few games" without a letter.</param>
/// <param name="Place">The mean final place ("3.62"); a dash under "Few games" without a letter, empty without the pool's numbers.</param>
/// <param name="Graded">The pool's numbers are in: the row has a medal (a dash without a letter).</param>
/// <param name="Rough">The place's interval is too wide to rank by: the medal is dimmed and the place muted.</param>
/// <param name="Mark">"for all boards" when the numbers are of every board, the player's tribe having none; else empty.</param>
/// <param name="Caption">The enlarged card's caption: the numbers or "few games".</param>
public sealed record TimewarpRow(
    string CardId, string Name, string Letter, string Medal, string Place, bool Graded, bool Rough, string Mark, string Caption) : IImmutableView
{
    public bool HasMark => Mark.Length > 0;

    public bool HasLetter => Letter.Length > 0;
}
