#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// Where the counters' tokens go, the same in both overlays' <c>CounterWrap</c>. The player's stand in the table's bottom
/// left corner: rows of <see cref="Room"/>, the first at the bottom, so a new counter never moves the ones already there.
/// The opponent's stand beside their hero, one under another, their right ends on one line; the third starts a column
/// left of the first two, since under them the opponent's minions stand.
/// </summary>
public static class CounterFlow
{
    /// <summary>The width of a row: three short counters or two long ones, clear of the hand.</summary>
    public const double Room = 262;

    /// <summary>Between two tokens of a row, and between two rows.</summary>
    public const double Gap = 10;

    /// <inheritdoc cref="Gap"/>
    public const double RowGap = 8;

    /// <summary>The most tokens in a column of the opponent's.</summary>
    public const int Column = 2;

    /// <summary>The top left corner of each token, and the size they take together.</summary>
    /// <param name="sizes">The tokens' sizes in order.</param>
    /// <param name="rival">The opponent's columns instead of the player's rows.</param>
    /// <param name="clear">How high the rows may reach at the left edge: a row that ends higher starts at <paramref name="indent"/> (the Battlegrounds leaderboard stands there).</param>
    /// <param name="indent">Where the rows over <paramref name="clear"/> start.</param>
    public static (IReadOnlyList<(double X, double Y)> Spots, double Width, double Height) Place(IReadOnlyList<(double Width, double Height)> sizes, bool rival,
        double clear = double.PositiveInfinity, double indent = 0)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        if (rival)
        {
            return Columns(sizes);
        }

        var spots = new (double X, double Y)[sizes.Count];
        double start = 0, x = 0, y = 0, row = 0, width = 0;
        for (var i = 0; i < sizes.Count; i++)
        {
            var size = sizes[i];
            if (i > 0 && x + Gap + size.Width > start + Room)
            {
                y += row + RowGap;
                row = 0;
                start = x = y + size.Height > clear ? Math.Max(0, indent) : 0;
            }
            else if (i > 0)
            {
                x += Gap;
            }

            spots[i] = (x, y);
            x += size.Width;
            row = Math.Max(row, size.Height);
            width = Math.Max(width, x);
        }

        var height = y + row;
        for (var i = 0; i < spots.Length; i++)
        {
            spots[i] = (spots[i].X, height - spots[i].Y - sizes[i].Height);
        }

        return (spots, width, height);
    }

    private static (IReadOnlyList<(double X, double Y)> Spots, double Width, double Height) Columns(IReadOnlyList<(double Width, double Height)> sizes)
    {
        // From the right end: how far left of it each token starts.
        var spots = new (double X, double Y)[sizes.Count];
        double right = 0, widest = 0, y = 0, height = 0;
        for (var i = 0; i < sizes.Count; i++)
        {
            if (i > 0 && i % Column == 0)
            {
                right += widest + Gap;
                widest = y = 0;
            }

            spots[i] = (right + sizes[i].Width, y);
            widest = Math.Max(widest, sizes[i].Width);
            height = Math.Max(height, y + sizes[i].Height);
            y += sizes[i].Height + RowGap;
        }

        var width = right + widest;
        for (var i = 0; i < spots.Length; i++)
        {
            spots[i] = (width - spots[i].X, spots[i].Y);
        }

        return (spots, width, height);
    }
}
