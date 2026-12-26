using Hearthpulse.Core;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// Where a movable panel goes and how big it is, the same in both overlays' <c>MovablePanel</c>: the spot a saved
/// placement gives, a panel kept on the screen, a drag that snaps and stays on it, the wheel's size step and the
/// placement saved from where the panel is. Sizes and spots are in surface units; the panels hand in what their UI
/// measured (a panel's size on screen, with its scale).
/// </summary>
public static class PanelLayout
{
    /// <summary>One wheel notch or size button changes the panel's size by this much.</summary>
    public const double ScaleStep = 0.05;

    /// <summary>The size one wheel notch or size button gives, in whole percents between the size limits.</summary>
    public static double StepScale(double scale, bool up) =>
        Math.Clamp(Math.Round(scale + (up ? ScaleStep : -ScaleStep), 2), PanelSnap.MinScale, PanelSnap.MaxScale);

    /// <summary>The size a saved placement gives, within the size limits whatever the settings file says.</summary>
    public static double PlacedScale(PanelPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return Math.Clamp(placement.Scale, PanelSnap.MinScale, PanelSnap.MaxScale);
    }

    /// <summary>The top-left corner a saved placement (fractions of the surface) gives on a surface of this size.</summary>
    public static (double X, double Y) PlacedSpot(PanelPlacement placement, double surfaceWidth, double surfaceHeight)
    {
        ArgumentNullException.ThrowIfNull(placement);
        return (placement.X * surfaceWidth, placement.Y * surfaceHeight);
    }

    /// <summary>
    /// What a panel's default margin is divided by: a panel anchored to the game's own screen (the mulligan strip under
    /// the offered cards) keeps its spot at any overlay scale, so its margin undoes that scale; others keep theirs.
    /// </summary>
    public static double DefaultMarginDivisor(bool gameAnchored, double overlayScale) => gameAnchored && overlayScale > 0 ? overlayScale : 1;

    /// <summary>The nearest a panel in the corner of the table comes to the screen's edge, in units of a 1080 high screen.</summary>
    public const double CornerEdge = 8;

    /// <summary>
    /// The left edge of a panel in the table's bottom left corner (the counters): <paramref name="margin"/>, given for a
    /// 16:9 screen, moves with the table on other shapes, and twice as fast toward the screen's edge where the field left
    /// of the table runs out, so on 4:3 the panel stands at the edge, clear of the hand. In surface units: the surface
    /// is 1080 high over the player's overlay scale, and the spot holds on the screen at any scale.
    /// </summary>
    public static double CornerLeft(double margin, double surfaceWidth, double overlayScale)
    {
        var scale = overlayScale > 0 ? overlayScale : 1;
        var field = ((surfaceWidth * scale) - 1440) / 2;
        return Math.Max(CornerEdge, Math.Min(margin - 240 + field, CornerEdge + (2 * field))) / scale;
    }

    /// <summary>
    /// The left edge of a panel at a spot of the table (the turn at its top left corner), or the right margin of one
    /// that stands by its right edge (the opponent's counters): <paramref name="margin"/>, given for a 16:9 screen, moves
    /// with the table, which the game keeps in the middle. In surface units, as <see cref="CornerLeft"/>.
    /// </summary>
    public static double TableLeft(double margin, double surfaceWidth, double overlayScale)
    {
        var scale = overlayScale > 0 ? overlayScale : 1;
        return Math.Max(CornerEdge, margin - 960 + (surfaceWidth * scale / 2)) / scale;
    }

    /// <summary>
    /// The saved spot pulled back inside the surface for a panel of <paramref name="width"/> x <paramref name="height"/>
    /// on screen (its content grew past an edge, or the surface got smaller).
    /// </summary>
    public static (double Left, double Top) KeepInside(double x, double y, double width, double height, double surfaceWidth, double surfaceHeight) =>
        (Math.Clamp(x, 0, Math.Max(0, surfaceWidth - width)), Math.Clamp(y, 0, Math.Max(0, surfaceHeight - height)));

    /// <summary>
    /// Where a dragged panel goes: its spot when the drag began moved by the pointer (<paramref name="dx"/>,
    /// <paramref name="dy"/>), pulled to the screen edges, the centre line and the other panels' edges
    /// (<see cref="PanelSnap.Snap(double, double, double, ReadOnlySpan{ValueTuple{double, double}})"/>), and kept on the
    /// surface.
    /// </summary>
    public static (double Left, double Top) DragSpot(
        double startX, double startY, double dx, double dy, double width, double height, double surfaceWidth, double surfaceHeight,
        ReadOnlySpan<(double Start, double End)> across, ReadOnlySpan<(double Start, double End)> down) =>
        (Math.Clamp(PanelSnap.Snap(startX + dx, width, surfaceWidth, across), 0, Math.Max(0, surfaceWidth - width)),
         Math.Clamp(PanelSnap.Snap(startY + dy, height, surfaceHeight, down), 0, Math.Max(0, surfaceHeight - height)));

    /// <summary>How far the name tag reaches past the panel's left edge, in line with the layout frame.</summary>
    public const double TagInset = 4;

    /// <summary>The height of the strip with the name tag and the panel's buttons; it reaches to the panel.</summary>
    public const double TagHeight = 26;

    /// <summary>How far under the panel the tag's row starts: clear of the corner marker, which reaches 6 below it.</summary>
    public const double TagBelowGap = 8;

    /// <summary>
    /// Where a panel's name tag with its buttons goes (<see cref="TagHeight"/> strip), as an offset from the panel's
    /// top-left corner in surface units: the panel as it is on screen, the tag <paramref name="tagWidth"/> wide with its
    /// row of buttons <paramref name="rowHeight"/> high; <paramref name="scale"/> is the tag's own scale (1 when it does
    /// not scale with the panel).
    /// <list type="bullet">
    /// <item>Above the panel when there is room for the strip above it; else under it, its row
    /// <see cref="TagBelowGap"/> under the panel's bottom (<c>Below</c>: the row keeps to the strip's bottom); else, a
    /// panel as tall as the screen, inside it at its top.</item>
    /// <item>From the panel's left edge; lined up with its right edge (<c>Right</c>: the parts go in mirrored order, the
    /// lock in the corner) when it would pass the screen's right side. Never outside the surface.</item>
    /// </list>
    /// </summary>
    public static (double X, double Y, bool Below, bool Right) TagSpot(
        double panelX, double panelY, double panelWidth, double panelHeight, double tagWidth, double rowHeight, double scale,
        double surfaceWidth, double surfaceHeight)
    {
        var inset = TagInset * scale;
        var x = -inset;
        var right = panelX + x + tagWidth > surfaceWidth;
        if (right)
        {
            x = panelWidth + inset - tagWidth;
        }

        x = Math.Clamp(panelX + x, 0, Math.Max(0, surfaceWidth - tagWidth)) - panelX;

        double y;
        var below = false;
        if (panelY - (TagHeight * scale) >= 0)
        {
            y = -TagHeight * scale;
        }
        else if (panelY + panelHeight + (TagBelowGap * scale) + rowHeight <= surfaceHeight)
        {
            below = true;
            y = panelHeight + ((TagBelowGap - TagHeight) * scale) + rowHeight;
        }
        else
        {
            y = inset;
        }

        return (x, y, below, right);
    }

    /// <summary>End Turn's top, and the bottom of the opponent's turn timer left of it, in units of a 1080 high screen; the timer grows up from there.</summary>
    private const double EndTurnTop = 448, TimerBottom = 492;

    /// <summary>A turn timer's plate ("turn-timer-opponent", "turn-timer").</summary>
    public const double TimerHeight = 36;

    /// <summary>How far down a panel left of End Turn may reach, clear of the button and the turn timers beside it, in surface units.</summary>
    public static double AboveEndTurn(double overlayScale)
    {
        var scale = overlayScale > 0 ? overlayScale : 1;
        return (Math.Min(EndTurnTop, TimerBottom - (TimerHeight * scale)) / scale) - 6;
    }

    /// <summary>
    /// The right margin and the width of a card list beside the player's: at its default <paramref name="margin"/>, or,
    /// where the number of the opponent's cards (<paramref name="count"/>, its left and right edges) stands in it, left of
    /// that number and narrower by as much.
    /// </summary>
    public static (double Right, double Width) LeftOfCount(double margin, double surfaceWidth, (double Left, double Right)? count)
    {
        var edge = surfaceWidth - margin;
        if (count is not { } number || number.Left - 6 >= edge || number.Right + 6 <= edge - CardRowLayout.Width)
        {
            return (margin, CardRowLayout.Width);
        }

        var right = number.Left - 6;
        return (surfaceWidth - right, Math.Max(CardRowLayout.MinWidth, CardRowLayout.Width - (edge - right)));
    }

    /// <summary>The opponent's list on a narrow screen under a large overlay: what the panels between the two lists leave of <see cref="CardRowLayout.Width"/>.</summary>
    public static double OpponentWidth(double surfaceWidth, double overlayScale)
    {
        var scale = overlayScale > 0 ? overlayScale : 1;
        // The opponent's counters (two columns, their right end 104 left of the centre), and the opened details of the
        // archetype and of the Graveyard side by side up to the player's list at its narrowest.
        const double counters = 104 + 258, sheets = 714;
        return Math.Floor(Math.Clamp(Math.Min((surfaceWidth / 2) - (counters / scale) - 6, surfaceWidth - sheets), CardRowLayout.MinWidth, CardRowLayout.Width));
    }

    /// <summary>
    /// The width that keeps such a list, <paramref name="width"/> wide up to <paramref name="right"/>, right of the
    /// opponent's Secrets (<paramref name="secrets"/>, their left and right edges); null where that is less than a list needs.
    /// </summary>
    public static double? RightOfSecrets(double right, double width, (double Left, double Right)? secrets)
    {
        if (secrets is not { } box || box.Right + 6 <= right - width || box.Left - 6 >= right)
        {
            return width;
        }

        return right - box.Right - 6 is >= CardRowLayout.MinWidth and var room ? Math.Floor(room) : null;
    }

    /// <summary>Space a fitted panel keeps from the screen's edge and from the panel it keeps clear of.</summary>
    public const double FitGap = 12;

    /// <summary>A fitted panel never gets less room than this, however crowded its column: a few rows stay readable.</summary>
    public const double FitFloor = 120;

    /// <summary>
    /// The height a panel that fits the screen may take, on screen (its scale included). A panel at its default spot at
    /// the bottom (<paramref name="growsUp"/>: the counters) grows upward to the screen's top; one at a top spot runs down
    /// to the screen's bottom edge, or to the panel under it in its column (<paramref name="below"/>: the counters under
    /// the opponent's list, when they are shown and overlap it across). A panel the player placed is only held to the whole screen's height: it is moved up
    /// rather than shortened (<see cref="KeepInside"/>). Long lists inside scroll instead of running off the screen.
    /// </summary>
    /// <param name="top">The panel's top on the surface.</param>
    /// <param name="height">Its height on screen now.</param>
    /// <param name="below">Left, right and top edge of the panel this one ends above, or null.</param>
    public static double Room(double top, double height, double left, double width, double surfaceHeight, bool placed, bool growsUp,
        (double Left, double Right, double Top)? below)
    {
        if (placed)
        {
            return Math.Max(FitFloor, surfaceHeight - (2 * FitGap));
        }

        if (growsUp)
        {
            return Math.Max(FitFloor, top + height - FitGap);
        }

        var floor = surfaceHeight;
        if (below is { } b && b.Left < left + width && b.Right > left && b.Top > top)
        {
            floor = Math.Min(floor, b.Top);
        }

        return Math.Max(FitFloor, floor - FitGap - top);
    }

    /// <summary>The placement saved for a panel whose top-left corner is at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static PanelPlacement Placement(double x, double y, double surfaceWidth, double surfaceHeight, double scale) => new()
    {
        X = surfaceWidth > 0 ? x / surfaceWidth : 0,
        Y = surfaceHeight > 0 ? y / surfaceHeight : 0,
        Scale = scale,
    };

    /// <summary>The opacity a panel's look gives (null: opaque), never fainter than <see cref="PanelLook.MinOpacity"/>.</summary>
    public static double LookOpacity(PanelLook? look) => Math.Clamp(look?.Opacity ?? 1, PanelLook.MinOpacity, 1);

    /// <summary>
    /// Whether another panel's edges pull a dragged one: it shows with a size, as a panel or as a layout-mode placeholder
    /// of its full size. A wide row's placeholder is only a label at one end of the row: its bounds are not where it shows.
    /// </summary>
    public static bool PullsDrags(bool visible, double width, bool shown, bool editing, bool stretchedPlaceholder) =>
        visible && width > 0 && (shown || (editing && stretchedPlaceholder));
}
