using System.Globalization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Controls;
#else
namespace Hearthpulse.UI.Controls;
#endif

/// <summary>A point of <see cref="StatsLineChart"/>: its value and the text shown for it (axis guides, latest tag).</summary>
public interface IChartValue
{
    double ChartValue { get; }

    string ChartLabel { get; }
}

/// <summary>What the y axis of a <see cref="StatsLineChart"/> says.</summary>
public enum ChartAxis
{
    /// <summary>The points' own labels (ranks, leagues): guides at the lowest and highest point, faint quarters.</summary>
    Labels,

    /// <summary>A number (MMR, rating): grid lines on round values (1, 2 or 5 × 10ⁿ) labelled in the current culture.</summary>
    Number,

    /// <summary>A percentage, the values 0..100 (a win rate): round grid lines as for a number, labelled as percentages.</summary>
    Percent,
}

/// <summary>A horizontal grid line of a chart: its value, its y and the label beside it.</summary>
internal readonly record struct GridLine(double Value, double Y, string Label);

/// <summary>
/// Where the custom charts of both UIs put things, in pixels of the control: the points, ticks, hover card and latest-value
/// tag of <see cref="StatsLineChart"/>, and the points, curve and tag of <see cref="RatingChart"/>. Numbers only: each UI measures its own
/// text, passes the widths in and draws with its own framework.
/// </summary>
internal static class ChartGeometry
{
    /// <summary>Line chart plot insets: room right of the last point, above the highest and for the game numbers below.</summary>
    public const double LineRight = 14;

    public const double LineTop = 16;

    public const double LineBottom = 26;

    /// <summary>Gap between the hovered point and its card.</summary>
    public const double CardGap = 18;

    /// <summary>Points are drawn as dots only while they are at least this far apart.</summary>
    public const double DotSpacing = 9;

    /// <summary>Space around the latest-value tag's text.</summary>
    public const double TagPaddingX = 7;

    public const double TagPaddingY = 2;

    /// <summary>Rating chart plot insets: room for the guide labels on the left, a little on the other sides.</summary>
    public const double RatingLeft = 44;

    public const double RatingRight = 12;

    public const double RatingTop = 12;

    public const double RatingBottom = 10;

    /// <summary>How far the latest-value tag sits above (or below) its point.</summary>
    private const double TagOffset = 14;

    /// <summary>Free room between two game numbers under the x axis.</summary>
    public const double TickGap = 16;

    /// <summary>The narrowest span of a percentage axis, in points.</summary>
    private const double PercentSpan = 10;

    /// <summary>Room a numeric axis keeps beyond its outermost value or grid line, as a share of the span.</summary>
    private const double GridPad = 0.06;

    /// <summary>
    /// Where each rating of a rating chart sits (two points or more), and its grid lines on round ratings
    /// (<see cref="GridValues"/>). The plot reaches from just under the lowest rating to just over the top line.
    /// </summary>
    public static RatingPlot Rating(IReadOnlyList<Hearthpulse.Core.Data.RatingPoint> points, double width, double height)
    {
        var (values, lo, hi) = Scale(points.Min(p => p.Rating), points.Max(p => p.Rating), ChartAxis.Number);
        double X(int i) => RatingLeft + ((width - RatingLeft - RatingRight) * i / (points.Count - 1));
        double Y(double rating) => RatingTop + ((height - RatingTop - RatingBottom) * (1 - ((rating - lo) / (hi - lo))));
        var at = new (double X, double Y)[points.Count];
        for (var i = 0; i < at.Length; i++)
        {
            at[i] = (X(i), Y(points[i].Rating));
        }

        return new RatingPlot(at, [.. values.Select(v => new GridLine(v, Y(v), AxisLabel(v, ChartAxis.Number)))]);
    }

    /// <summary>
    /// The round values a numeric axis from <paramref name="min"/> to <paramref name="max"/> draws its grid lines at: the
    /// step is the smallest of 1, 2 or 5 × 10ⁿ (at least 1) that is a third of the range or more, the lines are its multiples
    /// from the first at or over <paramref name="min"/> to the first at or over <paramref name="max"/>, and a step that gives
    /// fewer than 3 lines gets one smaller, more than 5 one larger. No range (one point, a flat line) counts as a tenth of
    /// the value (at least 1) around it. A percentage spans at least 10 points, kept inside 0..100: a win rate of 0 % or
    /// 100 % gets 0/5/10 or 90/95/100, not a "1 %" line that makes a scale up.
    /// </summary>
    public static IReadOnlyList<double> GridValues(double min, double max, ChartAxis axis = ChartAxis.Number)
    {
        if (axis == ChartAxis.Percent && max - min < PercentSpan)
        {
            var centre = Math.Clamp((min + max) / 2, PercentSpan / 2, 100 - (PercentSpan / 2));
            (min, max) = (centre - (PercentSpan / 2), centre + (PercentSpan / 2));
        }
        else if (max - min <= 0)
        {
            var range = Math.Max(1, Math.Abs(max) * 0.1);
            (min, max) = (max - (range / 2), max + (range / 2));
        }

        var step = RoundStep((max - min) / 3);
        var lines = Multiples(step);
        for (var tries = 0; tries < 4 && (lines.Count < 3 || lines.Count > 5); tries++)
        {
            var next = lines.Count < 3 ? Smaller(step) : Larger(step);
            if (next == step)
            {
                break;
            }

            step = next;
            lines = Multiples(step);
        }

        return axis == ChartAxis.Percent ? [.. lines.Where(v => v is >= 0 and <= 100)] : lines;

        List<double> Multiples(double s)
        {
            var list = new List<double>();
            for (var k = Math.Ceiling(min / s); k <= Math.Ceiling(max / s); k++)
            {
                // Ceiling of a small negative is −0, which would print as "-0".
                var value = k * s;
                list.Add(value == 0 ? 0 : value);
            }

            return list;
        }
    }

    /// <summary>A grid line's label: the current culture's digits and group separator, a true minus sign.</summary>
    public static string AxisLabel(double value, ChartAxis axis)
    {
        var culture = CultureInfo.CurrentCulture;
        var text = axis == ChartAxis.Percent ? (value / 100).ToString("P0", culture) : value.ToString("N0", culture);
        return text.Replace('-', '\u2212');
    }

    /// <summary>The smallest of 1, 2 or 5 × 10ⁿ that is <paramref name="atLeast"/> or more; 1 at least.</summary>
    private static double RoundStep(double atLeast)
    {
        var step = 1.0;
        while (step < atLeast)
        {
            step = Larger(step);
        }

        return step;
    }

    /// <summary>The next round step up: 1 → 2 → 5 → 10.</summary>
    private static double Larger(double step)
    {
        var power = Math.Pow(10, Math.Floor(Math.Log10(step) + 1e-9));
        var digit = Math.Round(step / power);
        return digit switch { < 2 => 2 * power, < 5 => 5 * power, _ => 10 * power };
    }

    /// <summary>The next round step down (10 → 5 → 2 → 1), never under 1.</summary>
    private static double Smaller(double step)
    {
        if (step <= 1)
        {
            return 1;
        }

        var power = Math.Pow(10, Math.Floor(Math.Log10(step) + 1e-9));
        var digit = Math.Round(step / power);
        return digit switch { > 2 => 2 * power, > 1 => power, _ => 0.5 * power };
    }

    /// <summary>
    /// A numeric axis over <paramref name="min"/>..<paramref name="max"/>: its grid values and the low and high ends of the
    /// plot, a little room beyond the lowest of point and line at the bottom and beyond the highest at the top.
    /// </summary>
    private static (IReadOnlyList<double> Values, double Lo, double Hi) Scale(double min, double max, ChartAxis axis)
    {
        var values = GridValues(min, max, axis);
        var lo = values.Count == 0 ? min : Math.Min(min, values[0]);
        var hi = values.Count == 0 ? max : Math.Max(max, values[^1]);
        var pad = Math.Max((hi - lo) * GridPad, 0.5);
        return (values, lo - pad, hi + pad);
    }

    /// <summary>
    /// A smooth line through <paramref name="p"/> (two points or more, left to right) as monotone cubic Béziers
    /// (Fritsch-Carlson): the curve never overshoots a point, so a dip or a peak is drawn exactly as deep as the value
    /// really went. One segment per gap; the line starts at the first point.
    /// </summary>
    public static CurveSegment[] MonotoneCurve(IReadOnlyList<(double X, double Y)> p)
    {
        var n = p.Count;
        var secant = new double[n - 1];
        for (var i = 0; i < n - 1; i++)
        {
            secant[i] = (p[i + 1].Y - p[i].Y) / (p[i + 1].X - p[i].X);
        }

        var slope = new double[n];
        slope[0] = secant[0];
        slope[n - 1] = secant[n - 2];
        for (var i = 1; i < n - 1; i++)
        {
            slope[i] = secant[i - 1] * secant[i] <= 0 ? 0 : (secant[i - 1] + secant[i]) / 2;
        }

        for (var i = 0; i < n - 1; i++)
        {
            if (secant[i] == 0)
            {
                slope[i] = 0;
                slope[i + 1] = 0;
                continue;
            }

            var a = slope[i] / secant[i];
            var b = slope[i + 1] / secant[i];
            var s = (a * a) + (b * b);
            if (s > 9)
            {
                var t = 3 / Math.Sqrt(s);
                slope[i] = t * a * secant[i];
                slope[i + 1] = t * b * secant[i];
            }
        }

        var segments = new CurveSegment[n - 1];
        for (var i = 0; i < n - 1; i++)
        {
            var third = (p[i + 1].X - p[i].X) / 3;
            segments[i] = new CurveSegment(
                p[i].X + third, p[i].Y + (slope[i] * third), p[i + 1].X - third, p[i + 1].Y - (slope[i + 1] * third), p[i + 1].X, p[i + 1].Y);
        }

        return segments;
    }

    /// <summary>
    /// Where each point of a line chart sits, the plot's left edge and the lowest and highest point. On a
    /// <see cref="ChartAxis.Labels"/> axis the left edge makes room for the wider of the two guide labels (the lowest and
    /// the highest point's own) and a flat line gets a little room above and below; on a numeric axis it makes room for
    /// the widest grid label and the plot spans the round grid lines (<see cref="GridValues"/>), which come back in
    /// <see cref="LinePlot.Grid"/>.
    /// </summary>
    public static LinePlot Line(
        IReadOnlyList<IChartValue> points, double width, double height, Func<string, double> labelWidth, ChartAxis axis = ChartAxis.Labels)
    {
        if (points.Count == 0)
        {
            return LinePlot.Empty;
        }

        int lowest = 0, highest = 0;
        for (var i = 1; i < points.Count; i++)
        {
            if (points[i].ChartValue < points[lowest].ChartValue) lowest = i;
            if (points[i].ChartValue > points[highest].ChartValue) highest = i;
        }

        var min = points[lowest].ChartValue;
        var max = points[highest].ChartValue;
        double left, lo, hi;
        IReadOnlyList<(double Value, string Label)> grid;
        if (axis == ChartAxis.Labels)
        {
            grid = [];
            left = Math.Ceiling(Math.Max(labelWidth(points[lowest].ChartLabel), labelWidth(points[highest].ChartLabel))) + 16;
            var pad = Math.Max((max - min) * 0.12, Math.Max(1, Math.Abs(max) * 0.004));
            (lo, hi) = (min - pad, max + pad);
        }
        else
        {
            (var values, lo, hi) = Scale(min, max, axis);
            grid = [.. values.Select(v => (v, AxisLabel(v, axis)))];
            left = Math.Ceiling(grid.Select(g => labelWidth(g.Label)).DefaultIfEmpty(0).Max()) + 16;
        }

        double Y(double value) => LineTop + ((height - LineTop - LineBottom) * (1 - ((value - lo) / (hi - lo))));
        var at = new (double X, double Y)[points.Count];
        for (var i = 0; i < at.Length; i++)
        {
            var x = points.Count == 1 ? (left + width - LineRight) / 2 : left + ((width - left - LineRight) * i / (points.Count - 1));
            at[i] = (x, Y(points[i].ChartValue));
        }

        return new LinePlot(at, left, lowest, highest) { Grid = [.. grid.Select(g => new GridLine(g.Value, Y(g.Value), g.Label))] };
    }

    /// <summary>The point nearest to <paramref name="x"/> across (the first of equals); 0 when there are none.</summary>
    public static int Nearest(IReadOnlyList<(double X, double Y)> at, double x)
    {
        var nearest = 0;
        for (var i = 1; i < at.Count; i++)
        {
            if (Math.Abs(at[i].X - x) < Math.Abs(at[nearest].X - x))
            {
                nearest = i;
            }
        }

        return nearest;
    }

    /// <summary>
    /// The hover card's top-left corner: right of the point, or left of it when it would not fit; centred on the point
    /// up and down, inside the control.
    /// </summary>
    public static (double X, double Y) Card((double X, double Y) point, double cardWidth, double cardHeight, double width, double height)
    {
        var x = point.X + CardGap + cardWidth <= width ? point.X + CardGap : Math.Max(0, point.X - CardGap - cardWidth);
        var y = Math.Clamp(point.Y - (cardHeight / 2), 0, Math.Max(0, height - cardHeight));
        return (x, y);
    }

    /// <summary>
    /// The points that get a game number under the x axis: always the first and the last, and between them as many evenly
    /// spread ones as keep every two neighbours <paramref name="labelWidth"/> (the widest number) plus <see cref="TickGap"/>
    /// apart.
    /// </summary>
    public static IReadOnlyList<int> Ticks(IReadOnlyList<(double X, double Y)> at, double labelWidth)
    {
        var count = at.Count;
        if (count < 3)
        {
            return [.. Enumerable.Range(0, count)];
        }

        var room = labelWidth + TickGap;
        for (var parts = (int)Math.Min(count - 1, Math.Floor((at[^1].X - at[0].X) / room)); parts >= 2; parts--)
        {
            var picks = Enumerable.Range(0, parts + 1).Select(i => (int)Math.Round((double)i * (count - 1) / parts)).Distinct().ToList();
            if (picks.Zip(picks.Skip(1)).All(p => at[p.Second].X - at[p.First].X >= room))
            {
                return picks;
            }
        }

        return [0, count - 1];
    }

    /// <summary>The left of a game number centred under its tick, kept between the plot's left edge and the control's right.</summary>
    public static double TickLabelX(double tickX, double labelWidth, double left, double width) =>
        Math.Max(left - (labelWidth / 2), Math.Min(tickX - (labelWidth / 2), width - labelWidth));

    /// <summary>True while the points stay far enough apart to be drawn as dots; a long history is just the line.</summary>
    public static bool DotsFit(IReadOnlyList<(double X, double Y)> at) =>
        at.Count <= 1 || (at[^1].X - at[0].X) / (at.Count - 1) >= DotSpacing;

    /// <summary>
    /// The latest value's tag: centred over its point (under it when there is no room above), kept between the plot's
    /// left edge and <paramref name="right"/> from the control's right edge; at the left edge when the plot is narrower
    /// than the tag. The text goes at <see cref="TagPaddingX"/>, <see cref="TagPaddingY"/> inside.
    /// </summary>
    public static (double X, double Y, double Width, double Height) Tag(
        (double X, double Y) point, double textWidth, double textHeight, double left, double right, double width)
    {
        var w = textWidth + (2 * TagPaddingX);
        var h = textHeight + (2 * TagPaddingY);
        var x = Math.Clamp(point.X - (w / 2), left, Math.Max(left, width - right - w));
        var y = point.Y - h - TagOffset < 0 ? point.Y + TagOffset : point.Y - h - TagOffset;
        return (x, y, w, h);
    }
}

/// <summary>
/// The small charts of the stats cards: <see cref="Sparkline"/> (a value per day, gaps where there is none),
/// <see cref="MiniBars"/> (a share per place with the community's as a tick) and <see cref="ResultBars"/> (wins under
/// losses per column). Numbers only, like <see cref="ChartGeometry"/>.
/// </summary>
internal static class SmallChartGeometry
{
    /// <summary>Space around a sparkline.</summary>
    public const double SparkPad = 3;

    /// <summary>Room under mini bars for the place numbers.</summary>
    public const double MiniBarsLabelHeight = 15;

    /// <summary>
    /// The unbroken stretches of a sparkline of <paramref name="count"/> slots: a null value breaks the line. A stretch of
    /// one point is drawn as a dot.
    /// </summary>
    public static IReadOnlyList<(double X, double Y)[]> SparkRuns(
        IReadOnlyList<double?> values, int count, double width, double height, double minimum, double maximum)
    {
        var span = Math.Max(1e-9, maximum - minimum);
        (double X, double Y) At(int i, double v) => (
            count == 1 ? width / 2 : SparkPad + ((width - (2 * SparkPad)) * i / (count - 1)),
            SparkPad + ((height - (2 * SparkPad)) * (1 - Math.Clamp((v - minimum) / span, 0, 1))));

        var runs = new List<(double X, double Y)[]>();
        var run = new List<(double X, double Y)>();
        foreach (var (value, i) in values.Select((v, i) => (v, i)))
        {
            if (value is { } v)
            {
                run.Add(At(i, v));
            }
            else if (run.Count > 0)
            {
                runs.Add([.. run]);
                run.Clear();
            }
        }

        if (run.Count > 0)
        {
            runs.Add([.. run]);
        }

        return runs;
    }

    /// <summary>
    /// Mini bars, one slot per value (at least one value or compare value): each bar's left and width, the height of its
    /// fill (0 for none, at least 2 otherwise), the y of the compare tick, and the x of the average-place marker
    /// (<paramref name="marker"/> is a place, 1-based, or NaN for none).
    /// </summary>
    public static MiniBarsPlot MiniBars(IReadOnlyList<double> values, IReadOnlyList<double> compare, double width, double height, bool labels, double marker)
    {
        var count = Math.Max(values.Count, compare.Count);
        var plot = height - (labels ? MiniBarsLabelHeight : 0);
        var max = Math.Max(1e-9, values.Concat(compare).DefaultIfEmpty(0).Max());
        var slot = width / count;
        var gap = Math.Min(4, slot * 0.25);
        var bars = new MiniBar[count];
        for (var i = 0; i < count; i++)
        {
            bars[i] = new MiniBar(
                (i * slot) + (gap / 2),
                Math.Max(1, slot - gap),
                i < values.Count && values[i] > 0 ? Math.Max(2, plot * values[i] / max) : 0,
                i < compare.Count && compare[i] > 0 ? Math.Round(plot - (plot * compare[i] / max)) + 0.5 : null);
        }

        // Place p is centred on its bar, so the marker's x is the centre of bar p plus the fraction.
        double? markerX = !double.IsNaN(marker) && marker >= 1 ? Math.Round((marker - 0.5) * slot) + 0.5 : null;
        return new MiniBarsPlot(plot, bars, markerX);
    }

    /// <summary>
    /// Result bars, one column per entry of the longer list (at least one): the baseline, the slot and bar widths and per
    /// column its left and the heights of its wins and losses, scaled so the busiest column fills the plot.
    /// </summary>
    public static ResultBarsPlot ResultBars(IReadOnlyList<int> wins, IReadOnlyList<int> losses, bool labels, double width, double height)
    {
        const double top = 18;
        var bottom = labels ? 20.0 : 4.0;
        var count = Math.Max(wins.Count, losses.Count);
        var plot = Math.Max(1, height - top - bottom);
        var slot = width / count;
        var bar = Math.Min(44, slot * 0.56);
        static int At(IReadOnlyList<int> list, int index) => index < list.Count ? list[index] : 0;
        var max = Math.Max(1, Enumerable.Range(0, count).Max(i => At(wins, i) + At(losses, i)));
        var columns = new ResultColumn[count];
        for (var i = 0; i < count; i++)
        {
            var (won, lost) = (At(wins, i), At(losses, i));
            columns[i] = new ResultColumn((slot * i) + ((slot - bar) / 2), won, lost, plot * won / max, plot * lost / max);
        }

        return new ResultBarsPlot(height - bottom, slot, bar, columns);
    }
}

/// <summary>One mini bar: left, width, fill height (0: none) and the compare tick's y (null: none).</summary>
internal sealed record MiniBar(double X, double Width, double Fill, double? Tick);

/// <summary>Laid-out mini bars: the plot's height (above the labels), the bars and the marker's x (null: none).</summary>
internal sealed record MiniBarsPlot(double Plot, IReadOnlyList<MiniBar> Bars, double? MarkerX);

/// <summary>One result column: its bar's left, the wins and losses and their heights.</summary>
internal sealed record ResultColumn(double X, int Won, int Lost, double WinHeight, double LossHeight);

/// <summary>Laid-out result bars: the baseline's y, each column's slot and bar width, and the columns.</summary>
internal sealed record ResultBarsPlot(double Baseline, double Slot, double Bar, IReadOnlyList<ResultColumn> Columns);

/// <summary>A laid-out rating chart: each rating's position and the grid lines on round ratings.</summary>
internal sealed record RatingPlot((double X, double Y)[] At, IReadOnlyList<GridLine> Grid);

/// <summary>One cubic Bézier of a curve: two control points and the end point.</summary>
internal readonly record struct CurveSegment(double X1, double Y1, double X2, double Y2, double X, double Y);

/// <summary>
/// A laid-out line chart: each point's position, the plot's left edge, the lowest and highest point and, on a numeric
/// axis, the grid lines (none on a <see cref="ChartAxis.Labels"/> axis).
/// </summary>
internal sealed record LinePlot((double X, double Y)[] At, double Left, int Lowest, int Highest)
{
    public static LinePlot Empty { get; } = new([], 10, 0, 0);

    public IReadOnlyList<GridLine> Grid { get; init; } = [];
}
