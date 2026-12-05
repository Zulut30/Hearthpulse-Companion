using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Hearthpulse.App.Controls;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The WPF MMR chart of "My stats" (a StatsLineChart on a number axis), the owner's two games 966 then 1180 (AC9): what
/// OnRender draws, read back with VisualTreeHelper.GetDrawing - solid 1 px Border lines at 1000, 1100 and 1200 where
/// ChartGeometry.Line puts them, labelled in Muted, no dashed min/max guide; the default axis of labels (the rank chart)
/// still draws those guides. The Avalonia twin is LocBindingTests.The_avalonia_mmr_chart_draws_its_grid_on_round_values.
/// </summary>
public sealed class StatsLineChartRenderTests
{
    private sealed record MmrPoint(double ChartValue, string ChartLabel) : IChartValue;

    [Fact]
    public void Wpf_mmr_chart_draws_its_grid_on_round_values() => WpfThread.RunThemed(() =>
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        IReadOnlyList<IChartValue> points = [new MmrPoint(966, "966"), new MmrPoint(1180, "1,180")];
        var chart = Arranged(points, ChartAxis.Number);
        var (shapes, texts) = Recorded(chart);

        var plot = ChartGeometry.Line(points, 400, 250, label => label.Length * 6, ChartAxis.Number);
        Assert.Equal([1000, 1100, 1200], plot.Grid.Select(g => g.Value));
        var border = Color(chart.FindResource("Border"));
        var grid = shapes.Where(d => d.Brush is null && d.Pen is { Thickness: 1 } pen && Color(pen.Brush) == border
            && d.Geometry is LineGeometry line && line.StartPoint.Y == line.EndPoint.Y).ToList();
        Assert.Equal(plot.Grid.Select(g => Math.Round(g.Y) + 0.5), grid.Select(d => ((LineGeometry)d.Geometry).StartPoint.Y));
        Assert.DoesNotContain(shapes, d => d.Pen?.DashStyle is { Dashes.Count: > 0 });

        var muted = Color(chart.FindResource("Muted"));
        Assert.Equal(["1,000", "1,100", "1,200"], texts.Where(t => Color(t.ForegroundBrush) == muted)
            .Select(t => new string([.. t.GlyphRun.Characters])));

        // The rank chart's axis of labels keeps its dashed guides at the lowest and highest point.
        Assert.Equal(2, Recorded(Arranged(points, ChartAxis.Labels)).Shapes.Count(d => d.Pen?.DashStyle is { Dashes.Count: > 0 }));
    });

    private static StatsLineChart Arranged(IReadOnlyList<IChartValue> points, ChartAxis axis)
    {
        var chart = new StatsLineChart { Points = points, Axis = axis };
        chart.Measure(new Size(400, 250));
        chart.Arrange(new Rect(0, 0, 400, 250));
        chart.UpdateLayout();
        return chart;
    }

    private static Color? Color(object? brush) => (brush as SolidColorBrush)?.Color;

    /// <summary>What <paramref name="visual"/> drew in OnRender: its shapes and its texts, in order.</summary>
    private static (List<GeometryDrawing> Shapes, List<GlyphRunDrawing> Texts) Recorded(Visual visual)
    {
        var shapes = new List<GeometryDrawing>();
        var texts = new List<GlyphRunDrawing>();
        void Walk(DrawingGroup? group)
        {
            if (group is null)
            {
                return;
            }

            foreach (var child in group.Children)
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

        Walk(VisualTreeHelper.GetDrawing(visual));
        return (shapes, texts);
    }
}
