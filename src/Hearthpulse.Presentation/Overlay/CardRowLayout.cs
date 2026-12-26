using System.Globalization;
using Hearthpulse.Core;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// One card of an overlay list, whichever list it is: the player's deck, the opponent's cards, the likely deck, the Arena
/// picks. <c>CardRow</c> of both UIs draws it in the look the player chose (<see cref="DeckStyle"/>).
/// </summary>
public interface ICardRow : IImmutableView
{
    string CardId { get; }

    string Name { get; }

    int Cost { get; }

    string Rarity { get; }

    /// <summary>Copies the row speaks of: left in the deck, played, picked.</summary>
    int Copies { get; }

    /// <summary>What stands in place of the copies ("1/2" of the likely deck), or empty.</summary>
    string Mark => string.Empty;

    /// <summary>No copy is left: the row goes out in its place.</summary>
    bool Gone => false;

    /// <summary>The card is only likely there (the opponent's meta list): its art is seen through.</summary>
    bool Guess => false;

    /// <summary>The card was made during the game.</summary>
    bool Created => false;

    /// <summary>The copies have just moved: the row flashes once.</summary>
    bool Changed => false;

    /// <summary>A number of the row's own beside the copies (the draw chance, the Arena score), or empty.</summary>
    string Note => string.Empty;

    /// <summary>The theme brush of <see cref="Note"/>.</summary>
    string NoteKey => "Muted";

    /// <summary>The line under the card's picture when the row is under the mouse, or null.</summary>
    string? Tip => null;
}

/// <summary>The strip of a card list the game's End Turn button shows through, from the top of the rows.</summary>
/// <param name="Tail">The height of what stands under the rows (the footer): it goes below the button too.</param>
public readonly record struct RowHole(double Top, double Bottom, double Tail)
{
    public bool IsNone => Bottom <= Top;
}

/// <summary>The rows of a list and the places they stand at (<see cref="CardRowLayout.Around"/>).</summary>
/// <param name="Row">The height of every row.</param>
/// <param name="Step">From the top of a row to the top of the next.</param>
/// <param name="Above">How many places are above End Turn.</param>
/// <param name="Places">How many rows are in sight at once; fewer than <paramref name="Count"/> only when the list goes round the button and scrolls.</param>
/// <param name="Below">Where the first place under the button begins.</param>
/// <param name="Total">The height of the list to scroll through.</param>
public readonly record struct RowSpread(double Row, double Step, int Count, int Above, int Places, double Below, double Total)
{
    /// <summary>Where the last row above End Turn ends, or null when the rows do not go round the button.</summary>
    public double? AboveEnd => Below > 0 && Above < Count ? Above * Step : null;

    /// <summary>The top of a row at a scroll position, or null for a row with no place now.</summary>
    public double? Top(int index, double offset)
    {
        var scrolls = Places < Count;
        var place = index - (scrolls ? (int)Math.Clamp(Math.Round(offset / Step), 0, Count - Places) : 0);
        return place < 0 || place >= Places ? null : (scrolls ? offset : 0) + (place < Above ? place * Step : Below + ((place - Above) * Step));
    }
}

/// <summary>Where the parts of a card row stand, in units of the row.</summary>
/// <param name="Bar">The width of the rarity bar at the left end.</param>
/// <param name="NoteRight">The right edge of the row's own number.</param>
/// <param name="Count">The box of the copies; no width when the row shows none.</param>
/// <param name="Gem">The rarity gem's width; 0 without one.</param>
public readonly record struct CardRowPlan(
    double Bar, double CostX, double CostSize, double NameX, double NameWidth, double NameSize, double ArtX, double ArtWidth,
    double NoteRight, (double X, double Y, double Width, double Height) Count, double CountSize, double GemX, double Gem)
{
    /// <summary>The share of a list row's art under the solid start of <c>TileArtFade</c>.</summary>
    private const double Faded = 0.35;

    /// <summary>The art of a list row begins to show where the name ends; one with next to no room left is not drawn.</summary>
    public CardRowPlan ArtAfter(double nameEnd)
    {
        var right = ArtX + ArtWidth;
        var width = Math.Min(ArtWidth, (right - nameEnd) / (1 - Faded));
        return width < 20 ? this with { ArtWidth = 0 } : this with { ArtX = right - width, ArtWidth = width };
    }
}

/// <summary>
/// The geometry of a card list in each look, the same in both UIs: how high a row is, how rows give up height when a long
/// deck would run off the screen, where the parts of a row stand and how a long name is set. A name is never cut: it takes a
/// second line, a little smaller, or shrinks.
/// </summary>
public static class CardRowLayout
{
    /// <summary>The width of a list; on a screen where End Turn leaves less room beside it, down to <see cref="MinWidth"/>.</summary>
    public const double Width = 260;

    /// <inheritdoc cref="Width"/>
    public const double MinWidth = 184;

    /// <summary>The height of a row in a compact list.</summary>
    public const double CompactHeight = 20;

    /// <summary>
    /// The least height of a row: a long list shrinks to its room like the trackers' lists do, since a list that scrolls
    /// takes the mouse from the game. One that needs even less scrolls, with rows of <see cref="CompactHeight"/>.
    /// </summary>
    public const double MinHeight = 14;

    /// <summary>The plate under the row's own number, wider than the number by this at each end; in the list the number stands beside the art, without a plate.</summary>
    public const double NotePad = 5;

    /// <summary>The rarity edge round a capsule.</summary>
    public const double CapsuleEdge = 2;

    /// <summary>How long a row whose copies moved stays lit.</summary>
    public static readonly TimeSpan Flash = TimeSpan.FromSeconds(1.4);

    /// <summary>A row's height with nothing in its way.</summary>
    public static double Height(DeckStyle style, bool compact) => (style, compact) switch
    {
        (DeckStyle.Capsules, false) => 40,
        (DeckStyle.Capsules, true) => 24,
        (_, false) => 34,
        _ => CompactHeight,
    };

    /// <summary>The line between two rows; the capsules carry their own edge.</summary>
    public static double Gap(DeckStyle style) => style == DeckStyle.List ? 1 : 0;

    /// <summary>
    /// The height every row takes when <paramref name="count"/> of them have <paramref name="room"/> to stand in; a hair
    /// under the exact share, so rounding never leaves a scroll bar beside rows that all fit.
    /// </summary>
    public static double Fit(DeckStyle style, bool compact, int count, double room)
    {
        var nominal = Height(style, compact);
        if (count <= 0 || double.IsInfinity(room))
        {
            return nominal;
        }

        var each = Math.Floor(((room / count) - Gap(style)) * 20) / 20;
        return Math.Min(each < MinHeight ? CompactHeight : each, nominal);
    }

    /// <summary>End Turn on the game's screen: from the screen's centre, and down, in units of a 1080-high screen.</summary>
    private const double ButtonLeft = 545, ButtonRight = 665, ButtonTop = 448, ButtonBottom = 545;

    /// <summary>The turn timers left of End Turn ("turn-timer-opponent", "turn-timer" at their default spots): their centre, half their width at overlay scale 1, and the line between them.</summary>
    private const double TimersCentre = 480, TimersHalf = 38, TimersMiddle = 496;

    /// <summary>A list's width at the screen's edge: the room right of End Turn, from <see cref="MinWidth"/> to <see cref="Width"/>.</summary>
    public static double WidthAt(double surfaceWidth, double overlayScale) =>
        Math.Floor(Math.Clamp((surfaceWidth / 2) - (ButtonRight / overlayScale), MinWidth, Width));

    /// <summary>A list this wide has no room for the portrait, the name and the number in one header.</summary>
    public static bool IsNarrow(double width) => width < 240;

    /// <summary>The strip End Turn takes from a panel at <paramref name="x"/>, <paramref name="width"/> wide; none beside the button.</summary>
    /// <param name="rowsTop">Where the rows begin on the surface.</param>
    /// <param name="panelScale">The panel's own scale: the strip is in the rows' units.</param>
    /// <param name="timers">The turn timers stand left of the button: a list that reaches them goes round them too.</param>
    public static RowHole HoleAt(double surfaceWidth, double overlayScale, double x, double width, double rowsTop, double panelScale, double tail, bool timers = false)
    {
        var centre = surfaceWidth / 2;
        var half = TimersHalf * overlayScale;
        var clock = timers && Meets(TimersCentre - half, TimersCentre + half);
        if (!clock && !Meets(ButtonLeft, ButtonRight))
        {
            return default;
        }

        var tall = clock ? (PanelLayout.TimerHeight + 4) * overlayScale : 0;
        var (top, bottom) = (((Math.Min(ButtonTop, TimersMiddle - tall) / overlayScale) - rowsTop) / panelScale,
            ((Math.Max(ButtonBottom, TimersMiddle + tall) / overlayScale) - rowsTop) / panelScale);
        return top <= 0 ? default : new RowHole(Math.Round(top), Math.Round(bottom), Math.Round(tail));

        bool Meets(double left, double right) => x < centre + (right / overlayScale) && x + width > centre + (left / overlayScale);
    }

    /// <summary>
    /// The rows above and below End Turn, all of one height. Without the button in the way every row stands above. A list
    /// longer than both parts scrolls a row at a time from the lower part into the upper one, never under the button.
    /// </summary>
    public static RowSpread Around(DeckStyle style, bool compact, int count, double room, RowHole hole)
    {
        var (row, gap) = (Fit(style, compact, count, room), Gap(style));
        if (hole.IsNone || double.IsInfinity(room) || (count * (row + gap)) + hole.Tail <= hole.Top)
        {
            return new RowSpread(row, row + gap, count, count, count, 0, count * (row + gap));
        }

        var least = Math.Min(MinHeight, row);
        while (row > least && Above(row) + Below(row) < count)
        {
            row = Math.Max(least, row - 0.5);
        }

        row = Above(row) + Below(row) < count ? Math.Min(CompactHeight, Height(style, compact)) : row;
        var (step, above) = (row + gap, Above(row));
        var places = Math.Min(count, above + Below(row));
        var end = hole.Bottom + ((places - above) * step);
        return new RowSpread(row, step, count, above, places, hole.Bottom, places == count ? end : room + ((count - places) * step));

        int Above(double height) => Math.Min(count, (int)(hole.Top / (height + gap)));
        int Below(double height) => Math.Max(0, (int)((room - hole.Bottom) / (height + gap)));
    }

    /// <summary>The text of the copies box: the list always says how many, the other looks only when there is more than one.</summary>
    public static string CountText(ICardRow row, DeckStyle style)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Mark.Length > 0)
        {
            return row.Mark;
        }

        if (style != DeckStyle.List)
        {
            return row.Copies > 1 ? row.Copies.ToString(CultureInfo.CurrentCulture) : string.Empty;
        }

        return row is { Rarity: "LEGENDARY", Copies: 1 } ? "★" : row.Copies.ToString(CultureInfo.CurrentCulture);
    }

    /// <summary>The theme brush of the name and the copies: a card that is out is faint, even a legendary; a tile has nothing behind it, so it goes out less.</summary>
    public static string InkKey(ICardRow row, DeckStyle style = DeckStyle.List)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Gone ? style == DeckStyle.Tiles ? "Muted" : "Faint" : row.Rarity == "LEGENDARY" ? "RarityLegendary" : "Text";
    }

    /// <summary>The theme brush of the rarity: the bar, the gem, the capsule's edge.</summary>
    public static string RarityKey(ICardRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Rarity switch
        {
            "RARE" => "RarityRare",
            "EPIC" => "RarityEpic",
            "LEGENDARY" => "RarityLegendary",
            _ => "RarityCommon",
        };
    }

    /// <summary>The rarity gem of the tiles stands only on the cards that are not common.</summary>
    public static bool HasGem(ICardRow row, DeckStyle style)
    {
        ArgumentNullException.ThrowIfNull(row);
        return style == DeckStyle.Tiles && row.Rarity is ("RARE" or "EPIC" or "LEGENDARY");
    }

    /// <summary>Where the parts of a row <paramref name="width"/> x <paramref name="height"/> stand.</summary>
    /// <param name="left">The list is at the screen's left edge: a capsule is round at its right end.</param>
    /// <param name="countWidth">The width of the copies' text, 0 when there is none.</param>
    /// <param name="noteWidth">The width of the row's own number, 0 when there is none.</param>
    public static CardRowPlan Plan(DeckStyle style, bool left, double width, double height, double countWidth, double noteWidth, bool gem)
    {
        var body = style == DeckStyle.Capsules ? height - (2 * CapsuleEdge) : height;
        var full = style == DeckStyle.Capsules ? 36d : 34d;
        var k = Math.Min(1, body / full);
        var (cost, name, art) = style switch
        {
            DeckStyle.Capsules => (30d, 14.5, 170d),
            DeckStyle.Tiles => (27d, 14.5, 132d),
            _ => (25d, 14d, 92d),
        };
        var pad = style switch { DeckStyle.List => 4 + 9d, DeckStyle.Tiles => 8d, _ => left ? 8d : 4 + CapsuleEdge };
        var gap = 9 * k;
        var nameX = (pad * (style == DeckStyle.List ? 1 : k)) + (cost * k) + gap;
        var right = style switch { DeckStyle.List => 0d, DeckStyle.Tiles => 10d, _ => left ? 14d : 10d };
        var edge = width - right;

        var gemSize = gem ? 11 * k : 0;
        var gemX = edge - (gemSize * 0.86);
        if (gem)
        {
            edge -= (gemSize * 1.72) + (gap / 2);
        }

        var box = style == DeckStyle.List ? Math.Max(28, countWidth + 8)
            : countWidth <= 0 ? 0 : Math.Max(24 * k, countWidth + (10 * k));
        var boxHeight = style == DeckStyle.List ? height : 24 * k;
        var count = (edge - box, (height - boxHeight) / 2, box, boxHeight);
        var artRight = style == DeckStyle.List ? width - box : width;
        if (box > 0)
        {
            edge -= box;
        }

        var notePad = style == DeckStyle.List ? 0 : NotePad;
        var noteRight = edge - (gap / 2) - notePad;
        if (noteWidth > 0)
        {
            edge = noteRight - noteWidth - notePad;
            artRight = style == DeckStyle.List ? Math.Min(artRight, edge - (gap / 2)) : artRight;
        }

        var artWidth = Math.Min(art * Math.Min(1, width / Width), Math.Max(0, artRight - nameX));
        return new CardRowPlan(style == DeckStyle.List ? 4 : 0, pad * (style == DeckStyle.List ? 1 : k), cost * k, nameX, Math.Max(20, edge - nameX - (gap / 2)),
            Math.Max(10, name * Math.Min(1, k * 1.15)), artRight - artWidth, artWidth, noteRight, count, 16 * Math.Min(1, k * 1.05), gemX, gemSize);
    }

    /// <summary>
    /// How a name is set in <paramref name="width"/> x <paramref name="height"/>: on one line at <paramref name="size"/> when
    /// it fits (or nearly), else on two a little smaller, whichever comes out larger. Never cut.
    /// </summary>
    /// <param name="measure">The width of a text at <paramref name="size"/>.</param>
    public static (string First, string Second, double Size) SetName(string name, double width, double height, double size, Func<string, double> measure)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(measure);
        var whole = measure(name);
        var one = whole <= width ? size : size * width / whole;
        if (one >= size * 0.93)
        {
            return (name, string.Empty, one);
        }

        var (first, second, longest) = (name, string.Empty, double.MaxValue);
        for (var at = name.IndexOf(' ', StringComparison.Ordinal); at > 0 && at < name.Length - 1; at = name.IndexOf(' ', at + 1))
        {
            var (head, tail) = (name[..at], name[(at + 1)..]);
            var wider = Math.Max(measure(head), measure(tail));
            if (wider < longest)
            {
                (first, second, longest) = (head, tail, wider);
            }
        }

        var two = Math.Min(Math.Min(size * 0.9, size * width / longest), (height - 2) / (2 * LineHeight));
        return second.Length > 0 && two > one ? (first, second, two) : (name, string.Empty, one);
    }

    /// <summary>The dark line round letters that lie on the game's own board.</summary>
    public const double Outline = 3.5;

    /// <summary>How strong a tile is drawn once its card is out.</summary>
    public const double GoneTile = 0.72;

    /// <summary>How strong the art of a card that is only likely there is drawn (<see cref="ICardRow.Guess"/>); its name stays whole.</summary>
    public const double GuessArt = 0.4;

    /// <summary>The distance between a name's two lines, in shares of its size.</summary>
    public const double LineHeight = 1.1;
}
