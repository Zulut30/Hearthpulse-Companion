#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Decks;
#else
using Hearthpulse.UI.Main.Decks;
#endif

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Share;
#else
namespace Hearthpulse.UI.Main.Share;
#endif

/// <summary>A number on a share picture: its label, the value, a line under it; <paramref name="Sign"/> colours the value
/// (+1 positive, -1 negative, 0 plain).</summary>
public sealed record ShareStat(string Label, string Value, string Detail = "", int Sign = 0)
{
    public bool HasDetail => Detail.Length > 0;
}

/// <summary>A Battlegrounds place chip on the recap: the place, gold-edged in the top half of the lobby.</summary>
public sealed record SharePlace(string Text, bool Top);

/// <summary>One mode of the session recap: its title, a portrait (class hero or Battlegrounds hero) and its numbers.</summary>
public sealed record RecapSection(string Title, string HeroCardId, IReadOnlyList<ShareStat> Stats, IReadOnlyList<SharePlace> Places)
{
    public bool HasPlaces => Places.Count > 0;
}

/// <summary>The session recap picture.</summary>
public sealed record SessionRecapCard(string When, IReadOnlyList<RecapSection> Sections, string Empty)
{
    public bool IsEmpty => Sections.Count == 0;
}

/// <summary>
/// The deck picture in both layouts: the list rows (as on the deck page), the curve, the class portrait and the facts line.
/// The cover splits the rows into two columns.
/// </summary>
public sealed record DeckPictureCard(
    string Name,
    string ClassName,
    string HeroCardId,
    string Facts,
    string Code,
    IReadOnlyList<DeckListRow> Rows,
    IReadOnlyList<DeckListRow> FirstColumn,
    IReadOnlyList<DeckListRow> SecondColumn,
    IReadOnlyList<ManaCurveBar> Curve)
{
    /// <summary>A deck row's height at least (the list keeps it) and at most (the cover's short decks grow to it).</summary>
    public const double RowHeight = 28;

    /// <inheritdoc cref="RowHeight"/>
    public const double RowMaxHeight = 36;

    /// <summary>The gap under every row (the row's bottom margin).</summary>
    public const double RowGap = 2;

    /// <summary>One list row with its gap.</summary>
    public const double RowPitch = RowHeight + RowGap;

    /// <summary>The cover's list area: 960 × 540 less the margins (40, 32) and the 360 left column.</summary>
    public const double CoverFieldWidth = 520;

    /// <inheritdoc cref="CoverFieldWidth"/>
    public const double CoverFieldHeight = 476;

    /// <summary>The smallest a card name gets, as the picture shows it (after the cover shrinks a long deck).</summary>
    public const double NameMinFontSize = 10;

    /// <summary>Rows in each of the cover's columns (the first holds the odd one): both columns split the height into as many
    /// even rows, so they start and end on the same lines.</summary>
    public int ColumnRows => FirstColumn.Count;

    /// <summary>
    /// One cover row with its gap, in whole pixels (layout rounding would push fractional rows past the field): rows grow
    /// from 28 up to 36 but never past the field, so a short deck stays a compact block instead of a sparse ladder; a deck
    /// over 15 rows a column takes 30 a row and the cover shrinks it as a whole to the field.
    /// </summary>
    public double CoverRowPitch => Math.Clamp(Math.Floor(CoverFieldHeight / Math.Max(1, ColumnRows)), RowPitch, RowMaxHeight + RowGap);

    /// <summary>The height the cover lays its two columns out in.</summary>
    public double CoverListHeight => ColumnRows * CoverRowPitch;

    /// <summary>How far below the field's top the list starts as shown: it stands on the field's middle line, as the class,
    /// name, facts and curve do (TASK-2026-11-25-polish S5), so a short deck leaves even bands above and below.</summary>
    public double CoverListTop => (CoverFieldHeight - (CoverListHeight * CoverScale)) / 2;

    /// <summary>How much the cover shrinks the list to fit the field (1 up to 15 rows a column).</summary>
    public double CoverScale => CoverListHeight > CoverFieldHeight ? CoverFieldHeight / CoverListHeight : 1;

    /// <summary>The list's layout width: wider by as much as the cover shrinks it, so a long deck still spans the field.</summary>
    public double CoverListWidth => CoverFieldWidth / CoverScale;

    /// <summary>The names' smallest size in the list's own units, so that after the shrink they show at least
    /// <see cref="NameMinFontSize"/> less a point (9 at 40 cards).</summary>
    public double CoverNameMinFontSize => Math.Max(NameMinFontSize, (NameMinFontSize - 1) / CoverScale);
}

/// <summary>
/// One part of the year in review (games with a deck, Battlegrounds, the card of the year): its heading and game count,
/// a portrait with the name it shows and what it is ("favourite class · 26 games"), a further line, and its numbers.
/// </summary>
public sealed record YearSection(string Title, string Count, string PortraitCardId, string Name, string Caption, string Note, IReadOnlyList<ShareStat> Stats)
{
    public bool HasCount => Count.Length > 0;

    public bool HasPortrait => PortraitCardId.Length > 0;

    /// <summary>The portrait row shows: a name or a portrait.</summary>
    public bool HasFeature => Name.Length > 0 || HasPortrait;

    public bool HasNote => Note.Length > 0;

    public bool HasStats => Stats.Count > 0;

    /// <summary>One row of equal tiles, however many there are: no tile is left alone on a second row.</summary>
    public int Columns => Math.Max(1, Stats.Count);
}

/// <summary>
/// The year in review: <paramref name="Title"/> for the window and the file, the big year and its caption on the
/// picture, the year's main number (<paramref name="Lead"/>, the games) with two more beside it, then the sections.
/// </summary>
public sealed record YearCard(
    string Title, string Subtitle, string Year, string Kicker, ShareStat? Lead, IReadOnlyList<ShareStat> Highlights,
    IReadOnlyList<YearSection> Sections, string Empty)
{
    public bool IsEmpty => Lead is null;
}
