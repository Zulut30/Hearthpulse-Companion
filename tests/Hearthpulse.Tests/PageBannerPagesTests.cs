using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Hearthpulse.Tests;

/// <summary>
/// The main window's pages open with their banner in both UIs (TASK-2026-12-05-main-window-banner, AC1, AC4, AC5), read
/// from the markup: on each of the eleven pages (ten trees: Standard and Wild share one) one <c>PageBanner</c> comes
/// first, with its subtitle in both languages, and the old title with its gold rule is gone; the headline tiles of Home,
/// Battlegrounds, Standard / Wild and Arena stand right under the banner in <c>BannerOverlap</c>, shown with My stats or
/// with tiles to show. How the banner and the tiles lay out is checked headless in <see cref="MainCompactLayoutTests"/>.
/// </summary>
public sealed class PageBannerPagesTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>What only arranges a page: the first element that is none of these is the page's first block.</summary>
    private static readonly HashSet<string> Layout = ["ScrollViewer", "StackPanel", "Grid"];

    /// <summary>The page trees of each UI: the page controls, and the pages the window writes itself.</summary>
    private static IEnumerable<(string Page, XElement Root)> Pages(bool wpf)
    {
        var folder = wpf ? "src/Hearthpulse.App/Main/Pages" : "src/Hearthpulse.UI/Main/Pages";
        var controls = wpf
            ? new[] { "OverviewPage", "BattlegroundsPage", "ConstructedPageView", "HistoryPage", "CollectionPage", "AchievementsPage", "WrappedPage", "SettingsPage" }
            : ["OverviewPage", "BattlegroundsPage", "ConstructedPageView", "HistoryPage", "CollectionPage", "AchievementsPage", "WrappedPage"];
        foreach (var control in controls)
        {
            yield return (control, Load($"{folder}/{control}.{(wpf ? "xaml" : "axaml")}"));
        }

        // WPF fills Arena and Brawl from the window's templates on their first visit; Avalonia writes them (and Settings) inline.
        var window = Load(wpf ? "src/Hearthpulse.App/Main/MainWindow.xaml" : "src/Hearthpulse.UI/Main/MainView.axaml");
        var inline = wpf ? new[] { "ArenaPageContent", "BrawlPageContent" } : ["PageArena", "PageBrawl", "PageSettings"];
        foreach (var name in inline)
        {
            yield return (name, window.Descendants().Single(e => (string?)e.Attribute(X + "Key") == name || Named(e) == name));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_page_opens_with_one_banner_and_no_old_title(bool wpf)
    {
        var pages = Pages(wpf).ToList();
        Assert.Equal(10, pages.Count);
        var subtitles = new[] { "en", "ru" }.Select(Strings).ToList();
        foreach (var (page, root) in pages)
        {
            var first = root.Descendants().First(e => Significant(e, root));
            Assert.True(first.Name.LocalName == "PageBanner", $"{page} opens with {first.Name.LocalName}");
            Assert.Single(root.Descendants(), e => e.Name.LocalName == "PageBanner");
            Assert.False(string.IsNullOrEmpty((string?)first.Attribute("Title")), $"{page}: a banner without its title");

            // 24 under the banner (design.md), on the banner or on the grid it shares with the tiles
            var gap = (string?)first.Attribute("Margin") ?? (first.Parent!.Name.LocalName == "Grid" ? (string?)first.Parent.Attribute("Margin") : null);
            Assert.True(gap == "0,0,0,24", $"{page}: {gap} under the banner");
            if (page == "WrappedPage")
            {
                // Recap's "working out" line keeps its room inside the banner, not under it (review m4 of P2)
                Assert.Contains(root.Descendants().Single(e => Named(e) == "Computing").Ancestors(), a => a == first);
            }

            // The subtitle is a Loc key of banner.json, in both languages
            var key = Assert.Single(Regex.Matches((string?)first.Attribute("Subtitle") ?? string.Empty, @"^\{i:Loc (Banner\.\w+\.Subtitle)\}$")).Groups[1].Value;
            Assert.All(subtitles, strings => Assert.False(string.IsNullOrWhiteSpace(strings.GetValueOrDefault(key)), $"{page}: {key}"));

            // The old head: the title style, the gold rule and the glyph beside the title
            var old = root.DescendantsAndSelf().SelectMany(e => e.Attributes()).Where(a => a.Value is "{StaticResource PageTitle}" or "{StaticResource PageRule}" or "{StaticResource PageGlyph}"
                || (a.Name.LocalName == "Classes" && a.Value.Split(' ').Any(c => c is "pageTitle" or "pageRule" or "pageGlyph" or "pageHead"))).ToList();
            Assert.True(old.Count == 0, $"{page}: {string.Join(", ", old)}");
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Settings_banner_takes_the_page_width_and_the_tabs_keep_to_780(bool wpf)
    {
        var settings = Pages(wpf).Single(p => p.Page is "SettingsPage" or "PageSettings").Root;
        var banner = settings.Descendants().Single(e => e.Name.LocalName == "PageBanner");
        Assert.DoesNotContain(banner.Ancestors().TakeWhile(a => a != settings), a => a.Attribute("MaxWidth") is not null);
        var tabs = settings.Descendants().Single(e => Named(e) == "SettingsTabsArea");
        Assert.Contains(tabs.Ancestors(), a => (string?)a.Attribute("MaxWidth") == "780");
    }

    /// <summary>
    /// The headline tiles: in a grid of two Auto rows the banner first, then the tiles in BannerOverlap (row 1). On a
    /// page with tabs they are lit with My stats and keep their room otherwise (the code spans the banner over them,
    /// BannerTiles); on Home and Arena they are there when there are tiles.
    /// </summary>
    [Theory]
    [InlineData(true, "BattlegroundsPage", "BgStatTiles", "{Binding IsChecked, ElementName=TabMine}")]
    [InlineData(true, "ConstructedPageView", "CtStatTiles", "{Binding IsChecked, ElementName=TabMyDecks}")]
    [InlineData(true, "OverviewPage", "OverviewTiles", "{Binding OverviewTiles, Converter={StaticResource Vis}}")]
    [InlineData(true, "ArenaPageContent", "ArenaStatTiles", "{Binding ArenaStatTiles, Converter={StaticResource Vis}}")]
    [InlineData(false, "BattlegroundsPage", "BgStatTiles", "{Binding #TabMine.IsChecked}")]
    [InlineData(false, "ConstructedPageView", "CtStatTiles", "{Binding #TabMyDecks.IsChecked}")]
    [InlineData(false, "OverviewPage", "OverviewTiles", "{Binding OverviewTiles, Converter={StaticResource Truthy}}")]
    [InlineData(false, "PageArena", "ArenaStatTiles", "{Binding ArenaStatTiles, Converter={StaticResource Truthy}}")]
    public void Headline_tiles_rise_onto_the_banner_right_under_it(bool wpf, string page, string tiles, string shown)
    {
        var root = Pages(wpf).Single(p => p.Page == page).Root;
        var banner = root.Descendants().Single(e => e.Name.LocalName == "PageBanner");
        var head = banner.Parent!;
        Assert.Equal("Grid", head.Name.LocalName);
        var rows = (string?)head.Attribute("RowDefinitions")
            ?? string.Join(",", head.Elements().Single(e => e.Name.LocalName == "Grid.RowDefinitions").Elements().Select(r => (string?)r.Attribute("Height")));
        Assert.Equal("Auto,Auto", rows);
        Assert.Null(banner.Attribute("Grid.Row"));

        var tabbed = page is "BattlegroundsPage" or "ConstructedPageView";
        var overlap = banner.ElementsAfterSelf().First();
        // A row a tab darkens reads nothing to UI Automation while dark (KpiRow); the others collapse
        Assert.Equal((tabbed ? "KpiRow" : "Border", "1"), (overlap.Name.LocalName, (string?)overlap.Attribute("Grid.Row")));
        Assert.Equal(wpf ? "{StaticResource BannerOverlap}" : "bannerOverlap", wpf ? (string?)overlap.Attribute("Style") : (string?)overlap.Attribute("Classes"));
        var list = Assert.Single(overlap.Elements());
        Assert.Equal(("ItemsControl", "{Binding " + tiles + "}"), (list.Name.LocalName, (string?)list.Attribute("ItemsSource")));

        var bound = tabbed
            ? overlap.Attributes().SingleOrDefault(a => a.Name.LocalName == "ContentMotion.Lit")
            : overlap.Attribute(wpf ? "Visibility" : "IsVisible");
        Assert.Equal(shown, bound?.Value);
        if (tabbed)
        {
            // The tiles keep their room: no visibility of their own, the tab hides them by their light alone
            Assert.Null(overlap.Attribute(wpf ? "Visibility" : "IsVisible"));
            var code = File.ReadAllText(Path.Combine(RepoFiles.Root, wpf ? "src/Hearthpulse.App/Main/Pages" : "src/Hearthpulse.UI/Main/Pages", page + (wpf ? ".xaml.cs" : ".axaml.cs")));
            Assert.Contains("BannerTiles.Span(Banner, TilesOverlap, ", code, StringComparison.Ordinal);
            Assert.Equal(("Banner", "TilesOverlap"), (Named(banner), Named(overlap)));
        }
    }

    /// <summary>The overlap belongs to the pages: the My stats views keep their other tile rows flat (AC4, AC7).</summary>
    [Fact]
    public void Stats_views_and_page_tiles_have_no_overlap_or_gold_rule_of_their_own()
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoFiles.Root, "src/Hearthpulse.App/Main/Stats"), "*.xaml")
            .Concat(Directory.EnumerateFiles(Path.Combine(RepoFiles.Root, "src/Hearthpulse.UI/Main/Stats"), "*.axaml")))
        {
            // A comment may name the overlap; an element of the view may not take it
            Assert.DoesNotContain(XDocument.Load(file).Root!.Descendants(), e => (string?)e.Attribute("Style") == "{StaticResource BannerOverlap}"
                || ((string?)e.Attribute("Classes"))?.Split(' ').Contains("bannerOverlap") == true);
        }

        // Home's and Collection's tiles have the KPI tile's plate and no gold line under their label
        foreach (var (file, key, plate) in new[]
        {
            ("src/Hearthpulse.App/Main/MainPages.xaml", "StatTileTemplate", "{StaticResource KpiTile}"), ("src/Hearthpulse.UI/Main/MainPages.axaml", "StatTileTemplate", "kpiTile"),
            ("src/Hearthpulse.App/Main/Pages/CollectionPage.xaml", "CollectionSumTile", "{StaticResource KpiTile}"), ("src/Hearthpulse.UI/Main/Pages/CollectionPage.axaml", "CollectionSumTile", "kpiTile"),
        })
        {
            var template = Load(file).Descendants().Single(e => (string?)e.Attribute(X + "Key") == key);
            var tile = template.Elements().First();
            Assert.Equal(plate, (string?)tile.Attribute("Style") ?? (string?)tile.Attribute("Classes"));
            Assert.DoesNotContain(template.Descendants(), e => ((string?)e.Attribute("Background"))?.Contains("AccentLine", StringComparison.Ordinal) == true);
        }
    }

    /// <summary>An element that shows something: not a layout panel, not inside the resources, styles or grid definitions.</summary>
    private static bool Significant(XElement element, XElement root) =>
        !element.Name.LocalName.Contains('.', StringComparison.Ordinal) && !Layout.Contains(element.Name.LocalName)
        && !element.Ancestors().TakeWhile(a => a != root).Any(a => a.Name.LocalName.Contains('.', StringComparison.Ordinal));

    private static Dictionary<string, string> Strings(string language) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(RepoFiles.Root, $"src/Hearthpulse.Core/Localization/Strings/{language}/banner.json")))!;

    private static string? Named(XElement e) => (string?)e.Attribute(X + "Name") ?? (string?)e.Attribute("Name");

    private static XElement Load(string relative) => XDocument.Load(Path.Combine(RepoFiles.Root, relative)).Root!;
}
