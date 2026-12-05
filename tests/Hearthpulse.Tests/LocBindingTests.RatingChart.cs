using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Hearthpulse.Core.Data;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.Tests;

public sealed partial class LocBindingTests
{
    /// <summary>
    /// The Avalonia rating chart draws its curve and latest-rating tag (as the WPF one) at every size it accepts, the tag
    /// kept at the plot's left edge when the plot is narrower than it; and with fewer than two points its empty text.
    /// The headless platform has no rasterizer, so what the chart draws is read back from a DrawingGroup: the glow under
    /// the line, the gradient stroke, and the PrimaryFill tag where ChartGeometry.Tag puts it over the latest point.
    /// The WPF twin is RatingChartRenderTests in Hearthpulse.Presentation.Tests.
    /// </summary>
    [Fact]
    public void The_avalonia_rating_chart_renders_at_any_width() => Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/"))
        {
            Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml"),
        };
        var app = Application.Current!;
        app.Styles.Add(theme);
        try
        {
            IReadOnlyList<RatingPoint> series = [new(new DateTime(2026, 10, 1), 6400), new(new DateTime(2026, 10, 2), 7250), new(new DateTime(2026, 10, 3), 7100)];
            foreach (var width in new[] { 40, 60, 100, 400 })
            {
                var chart = Arranged(series, width);
                using var bitmap = new RenderTargetBitmap(new PixelSize(width, 120));
                bitmap.Render(chart);
                bitmap.Render(Arranged([series[0]], width));

                var drawn = Drawn(chart);
                Assert.Contains(drawn, d => d.Pen is { Thickness: 7 });
                Assert.Contains(drawn, d => d.Pen is { Thickness: 2.4, Brush: LinearGradientBrush });
                var tag = Assert.Single(drawn, d => ReferenceEquals(d.Brush, ThemeBrushes.Get("PrimaryFill"))).Geometry!.Bounds;
                var last = ChartGeometry.Rating(series, width, 120).At[^1];
                var (x, y, _, _) = ChartGeometry.Tag(last, tag.Width - (2 * ChartGeometry.TagPaddingX), tag.Height - (2 * ChartGeometry.TagPaddingY),
                    ChartGeometry.RatingLeft, ChartGeometry.RatingRight, width);
                Assert.Equal(x, tag.X, 3);
                Assert.Equal(y, tag.Y, 3);
                Assert.True(tag.Bottom < last.Y, $"{width}px: the tag sits above the latest point");
            }

            // Solid grid lines on round ratings (6500, 7000, 7500), where ChartGeometry puts them; no dashed min/max guides.
            var plot = ChartGeometry.Rating(series, 400, 120);
            Assert.Equal([6500, 7000, 7500], plot.Grid.Select(g => g.Value));
            var lines = Drawn(Arranged(series, 400)).Where(d => d.Brush is null && d.Pen is { Thickness: 1 }).ToList();
            Assert.Equal(plot.Grid.Select(g => Math.Round(g.Y) + 0.5), lines.Select(d => d.Geometry!.Bounds.Y));
            Assert.All(lines, d => Assert.Null(d.Pen!.DashStyle));

            var single = Drawn(Arranged([new(new DateTime(2026, 10, 1), 6400)], 400));
            Assert.DoesNotContain(single, d => ReferenceEquals(d.Brush, ThemeBrushes.Get("PrimaryFill")) || d.Pen is { Thickness: 7 });
        }
        finally
        {
            app.Styles.Remove(theme);
        }
    });

    /// <summary>
    /// The MMR chart of "My stats" (a StatsLineChart on a number axis), the owner's two games 966 then 1180 (AC9): solid
    /// 1 px Border lines at 1000, 1100 and 1200, where ChartGeometry.Line puts them, labelled in Muted on the left, no
    /// dashed min/max guide. The same points on the default axis of labels (the rank chart) still draw those guides, so
    /// the chart draws what its Axis says. The WPF twin is StatsLineChartRenderTests in Hearthpulse.Presentation.Tests.
    /// </summary>
    [Fact]
    public void The_avalonia_mmr_chart_draws_its_grid_on_round_values() => Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/"))
        {
            Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml"),
        };
        var app = Application.Current!;
        app.Styles.Add(theme);
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            IReadOnlyList<IChartValue> points = [new MmrPoint(966, "966"), new MmrPoint(1180, "1,180")];
            var chart = new StatsLineChart { Points = points, Axis = ChartAxis.Number };
            chart.Measure(new Size(400, 250));
            chart.Arrange(new Rect(0, 0, 400, 250));
            var (shapes, texts) = Recorded(chart);

            var plot = ChartGeometry.Line(points, 400, 250, label => label.Length * 6, ChartAxis.Number);
            Assert.Equal([1000, 1100, 1200], plot.Grid.Select(g => g.Value));
            var border = ((ISolidColorBrush)ThemeBrushes.Get("Border")).Color;
            var grid = shapes.Where(d => d.Brush is null && d.Pen is { Thickness: 1, Brush: ISolidColorBrush b } && b.Color == border
                && d.Geometry!.Bounds.Height == 0).ToList();
            Assert.Equal(plot.Grid.Select(g => Math.Round(g.Y) + 0.5), grid.Select(d => d.Geometry!.Bounds.Y));
            Assert.DoesNotContain(shapes, d => d.Pen?.DashStyle is not null);

            var muted = ((ISolidColorBrush)ThemeBrushes.Get("Muted")).Color;
            Assert.Equal(["1,000", "1,100", "1,200"], texts.Where(t => t.Foreground is ISolidColorBrush f && f.Color == muted)
                .Select(t => t.GlyphRun!.Characters.ToString()));

            // The rank chart's axis of labels keeps its dashed guides at the lowest and highest point.
            var ranks = new StatsLineChart { Points = points };
            ranks.Measure(new Size(400, 250));
            ranks.Arrange(new Rect(0, 0, 400, 250));
            Assert.Equal(2, Recorded(ranks).Shapes.Count(d => d.Pen?.DashStyle is not null));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
            app.Styles.Remove(theme);
        }
    });

    private sealed record MmrPoint(double ChartValue, string ChartLabel) : IChartValue;

    /// <summary>What <paramref name="visual"/> draws: its shapes and its texts, in order.</summary>
    private static (List<GeometryDrawing> Shapes, List<GlyphRunDrawing> Texts) Recorded(Visual visual)
    {
        var group = new DrawingGroup();
        using (var context = group.Open())
        {
            visual.Render(context);
        }

        var shapes = new List<GeometryDrawing>();
        var texts = new List<GlyphRunDrawing>();
        void Walk(DrawingGroup g)
        {
            foreach (var child in g.Children)
            {
                switch (child)
                {
                    case GeometryDrawing geometry:
                        shapes.Add(geometry);
                        break;
                    case GlyphRunDrawing text:
                        texts.Add(text);
                        break;
                    case DrawingGroup inner:
                        Walk(inner);
                        break;
                }
            }
        }

        Walk(group);
        return (shapes, texts);
    }

    private static RatingChart Arranged(IReadOnlyList<RatingPoint> points, int width)
    {
        var chart = new RatingChart { Points = points };
        chart.Measure(new Size(width, 120));
        chart.Arrange(new Rect(0, 0, width, 120));
        Assert.Equal(width, chart.Bounds.Width);
        return chart;
    }

    /// <summary>The geometries <paramref name="chart"/> draws, in order (text left out).</summary>
    private static List<GeometryDrawing> Drawn(RatingChart chart)
    {
        var group = new DrawingGroup();
        using (var context = group.Open())
        {
            chart.Render(context);
        }

        var drawn = new List<GeometryDrawing>();
        void Walk(DrawingGroup g)
        {
            foreach (var child in g.Children)
            {
                if (child is GeometryDrawing geometry)
                {
                    drawn.Add(geometry);
                }
                else if (child is DrawingGroup inner)
                {
                    Walk(inner);
                }
            }
        }

        Walk(group);
        return drawn;
    }
}
