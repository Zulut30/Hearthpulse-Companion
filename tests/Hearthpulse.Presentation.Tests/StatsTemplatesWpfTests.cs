using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.App.Main;
using Hearthpulse.App.Main.Stats;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The WPF twins of the headless cases in StatsTemplatesTests (TASK-2026-12-05-main-window-banner, P3), built with the
/// theme: a KPI tile is the KpiTile plate with no 2-px gold rule under its label, and a place nobody finished on shows
/// its empty track, its place and a "—" in Muted, whole and with its tip.
/// </summary>
public sealed class StatsTemplatesWpfTests
{
    [Fact]
    public void Wpf_kpi_tile_has_no_rule_and_an_empty_place_keeps_its_track() => WpfThread.RunThemed(() =>
    {
        var view = new BattlegroundsStatsView();
        var tiles = new ItemsControl
        {
            ItemsSource = new[] { new StatTile("Highest MMR", "1 180", "+214 this period", 1) },
            ItemTemplate = (DataTemplate)view.FindResource("StatsTile"),
        };
        var places = new ItemsControl
        {
            ItemsSource = new[] { new BgPlaceRow("1st", "50 %", 1, true, "tip one"), new BgPlaceRow("5th", "0 %", 0, false, "tip five") },
            ItemTemplate = (DataTemplate)view.FindResource("BgPlaceRowTemplate"),
        };
        var host = new StackPanel { Width = 600, Children = { tiles, places } };
        host.Measure(new Size(600, 800));
        host.Arrange(new Rect(0, 0, 600, 800));
        host.UpdateLayout();

        var plate = Descendants<Border>(tiles).First(b => b.DataContext is StatTile);
        Assert.Same(Application.Current.FindResource("KpiTile"), plate.Style);
        Assert.DoesNotContain(Descendants<Border>(plate), b => b.Height == 2);
        Assert.Equal(Color(Application.Current.FindResource("Surface2")), Color(plate.Background));

        var muted = Color(Application.Current.FindResource("Muted"));
        var rows = Descendants<Grid>(places).Where(g => g.DataContext is BgPlaceRow && VisualTreeHelper.GetParent(g) is ContentPresenter).ToList();
        Assert.Equal(2, rows.Count);
        var empty = rows.Single(g => ((BgPlaceRow)g.DataContext).Empty);
        Assert.Equal(1, empty.Opacity);
        Assert.Equal("tip five", empty.ToolTip);
        var bar = Descendants<ProgressBar>(empty).Single();
        Assert.Equal(Visibility.Visible, bar.Visibility);
        Assert.True(bar.ActualWidth > 100, $"track {bar.ActualWidth}");
        Assert.Equal(Color(Application.Current.FindResource("Surface4")), Color(bar.Background));

        var shown = Descendants<TextBlock>(empty).Where(t => t.Visibility == Visibility.Visible).ToList();
        Assert.Equal(["5th", "—"], shown.Select(t => t.Text));
        Assert.All(shown, t => Assert.Equal(muted, Color(t.Foreground)));

        var full = rows.Single(g => !((BgPlaceRow)g.DataContext).Empty);
        var fullShown = Descendants<TextBlock>(full).Where(t => t.Visibility == Visibility.Visible).ToList();
        Assert.Equal(["1st", "50 %"], fullShown.Select(t => t.Text));
        Assert.NotEqual(muted, Color(fullShown[0].Foreground));
    });

    private static Color? Color(object? brush) => (brush as SolidColorBrush)?.Color;

    private static IEnumerable<T> Descendants<T>(DependencyObject node) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var deeper in Descendants<T>(child))
            {
                yield return deeper;
            }
        }
    }
}
