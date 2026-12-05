using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Stats;

namespace Hearthpulse.Tests;

/// <summary>
/// The My Stats templates after the page banner (TASK-2026-12-05-main-window-banner, P3), in both UIs: a KPI tile is the
/// banner's KpiTile with no gold rule under its label, and a place of "Where you finish" nobody finished on keeps its row
/// whole - a visible empty track, the place and a "—" in Muted - with its tip. The headline rows live on the pages now,
/// not in the Battlegrounds and Arena stats views. The Avalonia templates are built headless; the WPF ones are read from
/// their XAML (StatsTemplatesWpfTests in the Windows suite builds them).
/// </summary>
public sealed class StatsTemplatesTests
{
    private const string WpfResources = "src/Hearthpulse.App/Main/Stats/StatsResources.xaml";
    private const string AvaloniaResources = "src/Hearthpulse.UI/Main/Stats/StatsResources.axaml";
    private const string AvaloniaStyles = "src/Hearthpulse.UI/Main/Stats/StatsStyles.axaml";

    [Theory]
    [InlineData(WpfResources, "StatsTile")]
    [InlineData(AvaloniaResources, "StatsTile")]
    [InlineData("src/Hearthpulse.App/Main/Cards/CardPageView.xaml", "CardTile")]
    [InlineData("src/Hearthpulse.UI/Main/Cards/CardPageView.axaml", "CardTile")]
    public void A_kpi_tile_is_the_banner_tile_with_no_rule_under_its_label(string file, string key)
    {
        var tile = Keyed(Load(file), key);
        var plate = tile.Elements().Single(e => e.Name.LocalName == "Border");
        Assert.True((string?)plate.Attribute("Style") == "{DynamicResource KpiTile}" || (string?)plate.Attribute("Classes") == "kpiTile",
            $"{file}: the tile is {plate}");

        // No 2-px gold rule, no gold at all, inside the tile.
        Assert.DoesNotContain(tile.Descendants(), e => (string?)e.Attribute("Height") == "2");
        Assert.DoesNotContain("AccentLine", tile.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The charts that draw round grid lines say so in their markup: the MMR chart a number, the deck's win rate a
    /// percentage; the rank chart keeps its league labels (no Axis). Without it the MMR chart falls back to min/max guides.
    /// </summary>
    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Stats/BattlegroundsStatsView.xaml", "RatingChart", "Number")]
    [InlineData("src/Hearthpulse.UI/Main/Stats/BattlegroundsStatsView.axaml", "RatingChart", "Number")]
    [InlineData("src/Hearthpulse.App/Main/Decks/DeckDetailsView.xaml", "WinRateChart", "Percent")]
    [InlineData("src/Hearthpulse.UI/Main/Decks/DeckDetailsView.axaml", "WinRateChart", "Percent")]
    [InlineData("src/Hearthpulse.App/Main/Stats/ConstructedStatsView.xaml", "RankChart", null)]
    [InlineData("src/Hearthpulse.UI/Main/Stats/ConstructedStatsView.axaml", "RankChart", null)]
    public void Each_line_chart_names_its_axis(string file, string chart, string? axis)
    {
        var charts = Load(file).Descendants().Where(e => e.Name.LocalName == "StatsLineChart").ToList();
        var named = Assert.Single(charts, e => e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == chart));
        Assert.Equal(axis, (string?)named.Attribute("Axis"));
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Stats/BattlegroundsStatsView.xaml", "BgStatTiles")]
    [InlineData("src/Hearthpulse.UI/Main/Stats/BattlegroundsStatsView.axaml", "BgStatTiles")]
    [InlineData("src/Hearthpulse.App/Main/Stats/ArenaStatsView.xaml", "ArenaStatTiles")]
    [InlineData("src/Hearthpulse.UI/Main/Stats/ArenaStatsView.axaml", "ArenaStatTiles")]
    public void The_headline_tiles_are_not_in_the_stats_views(string file, string tiles) =>
        Assert.DoesNotContain(Load(file).Descendants(), e => (string?)e.Attribute("ItemsSource") == $"{{Binding {tiles}}}");

    [Theory]
    [InlineData(WpfResources)]
    [InlineData(AvaloniaResources)]
    public void An_empty_place_keeps_its_track_and_says_a_muted_dash(string file)
    {
        var row = Keyed(Load(file), "BgPlaceRowTemplate");
        var grid = row.Elements().Single(e => e.Name.LocalName == "Grid");

        // The row no longer sinks back: no opacity on it, the tip stays.
        Assert.Null(grid.Attribute("Opacity"));
        Assert.Contains(grid.Attributes(), a => a.Name.LocalName is "ToolTip" or "ToolTip.Tip" && a.Value == "{Binding Tip}");

        // The bar (its track) is always there; the share and the dash take turns in the last column, the dash in Muted.
        var bar = grid.Elements().Single(e => e.Name.LocalName == "ProgressBar");
        Assert.Null(bar.Attribute("Visibility"));
        Assert.Null(bar.Attribute("IsVisible"));
        var dash = grid.Elements().Single(e => (string?)e.Attribute("Text") == "—");
        Assert.Equal("{StaticResource Muted}", (string?)dash.Attribute("Foreground"));
        Assert.Contains(dash.Attributes(), a => a.Value is "{Binding Empty, Converter={StaticResource Vis}}" or "{Binding Empty}");
    }

    [Theory]
    [InlineData(WpfResources)]
    [InlineData(AvaloniaStyles)]
    public void The_share_track_is_the_lighter_surface_that_shows_on_a_card(string file)
    {
        var text = File.ReadAllText(Path.Combine(RepoFiles.Root, file));
        var style = file.EndsWith(".xaml", StringComparison.Ordinal)
            ? Keyed(XDocument.Parse(text).Root!, "ShareBar")
            : XDocument.Parse(text).Root!.Elements().First(e => (string?)e.Attribute("Selector") == "ProgressBar.shareBar");
        Assert.Equal("{StaticResource Surface4}", Setter(style, "Background"));
    }

    /// <summary>Avalonia, built headless with the theme: an empty place shows its track, a Muted place and dash, no share.</summary>
    [Fact]
    public void Avalonia_empty_place_renders_its_track_and_a_muted_dash() => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        var view = new BattlegroundsStatsView();
        Assert.True(view.TryFindResource("BgPlaceRowTemplate", out var template));
        BgPlaceRow[] rows = [new("1st", "50 %", 1, true, "tip one"), new("5th", "0 %", 0, false, "tip five")];
        var list = new ItemsControl { ItemsSource = rows, ItemTemplate = (Avalonia.Controls.Templates.IDataTemplate)template! };
        ((Panel)view.Content!).Children.Insert(0, list);
        var window = new Window { Width = 600, Height = 400, Content = view };
        window.Resources["UiFont"] = FontFamily.Default;
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var grids = list.GetVisualDescendants().OfType<Grid>().Where(g => g.DataContext is BgPlaceRow && g.Parent is Avalonia.Controls.Presenters.ContentPresenter).ToList();
            Assert.Equal(2, grids.Count);
            var empty = grids.Single(g => ((BgPlaceRow)g.DataContext!).Empty);
            Assert.Equal(1, empty.Opacity);
            Assert.Equal("tip five", ToolTip.GetTip(empty));

            var bar = empty.GetVisualDescendants().OfType<ProgressBar>().Single();
            Assert.True(bar.IsEffectivelyVisible);
            Assert.True(bar.Bounds.Width > 100, $"track {bar.Bounds.Width}");
            Assert.Equal(((ISolidColorBrush)ThemeBrushes.Get("Surface4")).Color, ((ISolidColorBrush)bar.Background!).Color);

            var muted = ((ISolidColorBrush)ThemeBrushes.Get("Muted")).Color;
            var shown = empty.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
            Assert.Equal(["5th", "—"], shown.Select(t => t.Text));
            Assert.All(shown, t => Assert.Equal(muted, ((ISolidColorBrush)t.Foreground!).Color));

            // A place with games keeps its share and its bright place.
            var full = grids.Single(g => !((BgPlaceRow)g.DataContext!).Empty);
            var fullShown = full.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
            Assert.Equal(["1st", "50 %"], fullShown.Select(t => t.Text));
            Assert.NotEqual(muted, (fullShown[0].Foreground as ISolidColorBrush)?.Color);
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    private static XElement Load(string relative) => XDocument.Load(Path.Combine(RepoFiles.Root, relative)).Root!;

    private static XElement Keyed(XElement root, string key) =>
        root.Descendants().Single(e => e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == key));

    private static string? Setter(XElement style, string property) =>
        (string?)style.Elements().SingleOrDefault(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == property)?.Attribute("Value");
}
