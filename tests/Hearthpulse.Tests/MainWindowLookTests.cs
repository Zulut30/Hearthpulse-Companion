using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.CardPool;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.Tests;

/// <summary>
/// Main-window text and layout rules that hold in both UIs: deck names as the player reads them, one percent format,
/// and the page layout read from the XAML (no render: the checks run on the markup).
/// </summary>
public sealed class MainWindowLookTests
{
    [Theory]
    [InlineData("Рыцарь смерти3", "Рыцарь смерти 3")]
    [InlineData("Mage2", "Mage 2")]
    [InlineData("Deck123", "Deck 123")]
    [InlineData("Deck1234", "Deck1234")]
    [InlineData("Zoo 2", "Zoo 2")]
    [InlineData("R2D2", "R2D2")]
    [InlineData("XL7", "XL7")]
    [InlineData("2024", "2024")]
    [InlineData("Aggro Druid", "Aggro Druid")]
    [InlineData("", "")]
    public void Deck_names_get_the_space_Hearthstone_leaves_out_before_a_copy_number(string name, string expected) =>
        Assert.Equal(expected, DeckName.Display(name));

    [Fact]
    public void Percentages_follow_the_number_culture_everywhere()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
            var ru = 0.552.ToString("P1", CultureInfo.CurrentCulture);
            Assert.Equal(ru.Replace("55,2", "12,8"), new PoolMechanic("TAUNT", "Taunt", 3, 12.8).PercentText);
            Assert.EndsWith(0.5.ToString("P0", CultureInfo.CurrentCulture), BattlegroundsMeta.BracketLabel(50));

            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            Assert.Equal("12.8%", new PoolMechanic("TAUNT", "Taunt", 3, 12.8).PercentText);
            Assert.Equal("top 50%", BattlegroundsMeta.BracketLabel(50));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void Both_main_windows_show_own_stats_only_on_battlegrounds_standard_and_wild()
    {
        var wpf = WithPages(Load("src/Hearthpulse.App/Main/MainWindow.xaml"), "src/Hearthpulse.App/Main/Pages", "*.xaml").ToList();
        var ava = WithPages(Load("src/Hearthpulse.UI/Main/MainView.axaml"), "src/Hearthpulse.UI/Main/Pages", "*.axaml").ToList();
        foreach (var markup in new[] { wpf, ava })
        {
            // The player's stats and their period, once each.
            foreach (var name in new[] { "CtStats", "CtPeriodBar", "BgStats", "BgPeriodBar" })
            {
                Assert.Single(markup, e => Named(e) == name);
            }

            // No community tab, tier list, MMR slice or tab row: those are on the site.
            Assert.DoesNotContain(markup, e => Named(e) is { } name && RemovedParts.Contains(name));
            Assert.DoesNotContain(markup, e => (string?)e.Attribute("GroupName") is "CtTab" or "BgTab" or "Bracket");
            Assert.DoesNotContain(markup, e => e.Name.LocalName is "ConstructedMetaView" or "BattlegroundsTiersView" or "TabRowPanel");
        }
    }

    private static readonly string[] RemovedParts =
        ["TabMine", "TabHeroes", "TabComps", "TabTrinkets", "TabCards", "TabMyDecks", "TabMetaTiers", "TabMetaDecks", "TabMetaMatchups", "CtMeta", "BgTiers", "BracketPicker", "BgOwnCard"];

    [Fact]
    public void Battlegrounds_hero_table_heads_show_only_over_rows_in_both_UIs()
    {
        foreach (var path in new[] { "src/Hearthpulse.App/Main/Stats/BattlegroundsStatsView.xaml", "src/Hearthpulse.UI/Main/Stats/BattlegroundsStatsView.axaml" })
        {
            var view = Load(path);
            var head = view.Descendants().Single(e => e.Name.LocalName == "TextBlock" && (string?)e.Attribute("Text") == "{i:Loc Stats.Bg.Hero}");
            var guarded = head.Ancestors().Any(a => ((string?)a.Attribute("Visibility") ?? (string?)a.Attribute("IsVisible"))?.Contains("BgHeroPerf") == true);
            Assert.True(guarded, path);
            var empty = view.Descendants().Single(e => (string?)e.Attribute("Content") == "{i:Loc Stats.Bg.NoHeroes}");
            Assert.Equal("ContentControl", empty.Name.LocalName);
        }
    }

    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string? Named(XElement e) => (string?)e.Attribute(X + "Name") ?? (string?)e.Attribute("Name");

    /// <summary>
    /// A style of the Avalonia main view that picks an element by name reaches only the view's own names: an element moved
    /// into a page control (Main/Pages) keeps its name in the page's scope, so such a style is matched by a class instead
    /// ("Grid#PageHistory" silently stopped matching when the History grid moved and the name went to the page tag).
    /// </summary>
    [Fact]
    public void Main_view_styles_by_name_find_names_of_the_view_itself()
    {
        var view = Load("src/Hearthpulse.UI/Main/MainView.axaml");
        var elements = view.Descendants().Where(e => Named(e) is not null).Select(e => (e.Name.LocalName, Named(e)!)).ToHashSet();
        var selected = view.Descendants().Where(e => e.Name.LocalName == "Style")
            .SelectMany(e => System.Text.RegularExpressions.Regex.Matches((string?)e.Attribute("Selector") ?? string.Empty, @"(\w+)#(\w+)"))
            .Select(m => (m.Groups[1].Value, m.Groups[2].Value))
            .ToList();

        Assert.NotEmpty(elements);
        Assert.All(selected, pick => Assert.Contains(pick, elements));
    }

    /// <summary>The elements of a main window and of every page control in <paramref name="folder"/>.</summary>
    private static IEnumerable<XElement> WithPages(XElement window, string folder, string pattern) =>
        window.Descendants().Concat(Directory.EnumerateFiles(Path.Combine(RepoFiles.Root, folder), pattern)
            .SelectMany(f => XDocument.Load(f).Root!.Descendants()));

    /// <summary>CC BY 3.0 asks for the author of each glyph: every game-icons.net icon the app draws is credited, with its author, in each notice that ships.</summary>
    [Fact]
    public void Every_game_icons_glyph_is_credited_with_its_author_in_every_notice()
    {
        var data = File.ReadAllText(Path.Combine(RepoFiles.Root, "src/Hearthpulse.Presentation/Infrastructure/GameIconData.cs"));
        var glyphs = Regex.Matches(data, "\"(?<icon>[a-z-]+)\" by (?<author>\\w+) \\(https://game-icons\\.net/1x1/").ToList();
        Assert.Equal(Regex.Matches(data, "public const string ").Count, glyphs.Count);
        foreach (var notice in new[] { "THIRD-PARTY-NOTICES.txt", "installer/windows/notice.txt", "installer/linux/README.txt", "installer/macos/README.txt" })
        {
            var text = File.ReadAllText(Path.Combine(RepoFiles.Root, notice));
            Assert.Contains("game-icons.net", text, StringComparison.Ordinal);
            Assert.Contains("CC BY 3.0", text.Replace("CC-BY-3.0", "CC BY 3.0", StringComparison.Ordinal), StringComparison.Ordinal);
            Assert.All(glyphs, g =>
            {
                Assert.Contains($"\"{g.Groups["icon"].Value}\"", text, StringComparison.Ordinal);
                Assert.Contains(g.Groups["author"].Value, text, StringComparison.OrdinalIgnoreCase);
            });
        }
    }

    /// <summary>
    /// "Hero in page headers" (Settings > Appearance: by page, one hero, none) writes AppSettings.PageHeroes and
    /// BackgroundHero; the window hands the page's hero and its strength to every PageBanner once, on its content grid
    /// (each banner finds that grid and follows it; not inherited), and no longer draws a hero of its own. In the
    /// banner's template the art box is 0.9 opaque, its inner layer at the chosen strength, the wash at half under the
    /// art, in both UIs.
    /// </summary>
    [Fact]
    public void Background_characters_switch_and_backdrop_are_bound_in_both_UIs()
    {
        foreach (var (settings, window, theme) in new[]
                 {
                     ("src/Hearthpulse.App/Main/SettingsTabs/AppearanceSettings.xaml", "src/Hearthpulse.App/Main/MainWindow.xaml", "src/Hearthpulse.App/Main/MainLook.xaml"),
                     ("src/Hearthpulse.UI/Main/SettingsTabs/AppearanceSettings.axaml", "src/Hearthpulse.UI/Main/MainView.axaml", "src/Hearthpulse.UI/Themes/Theme.axaml"),
                 })
        {
            foreach (var choice in new[] { "BackgroundAuto", "BackgroundChosen", "BackgroundOff" })
            {
                Assert.Contains(Load(settings).Descendants(), e => e.Name.LocalName == "RadioButton" && ((string?)e.Attribute("IsChecked"))?.StartsWith("{Binding " + choice, StringComparison.Ordinal) == true);
            }

            var view = Load(window);
            var host = Assert.Single(view.Descendants(), e => e.Attributes().Any(a => a.Name.LocalName == "PageBanner.Hero"));
            Assert.Equal("{Binding PageHero}", (string?)host.Attributes().Single(a => a.Name.LocalName == "PageBanner.Hero"));
            Assert.Equal("{Binding BackgroundIntensity}", (string?)host.Attributes().Single(a => a.Name.LocalName == "PageBanner.HeroStrength"));
            Assert.Equal(host, Assert.Single(view.Descendants(), e => e.Attributes().Any(a => a.Name.LocalName == "PageBanner.HeroStrength")));
            Assert.Contains(host.Descendants(), e => e.Attributes().Any(a => a.Name.LocalName is "Name" && a.Value == "PageOverview"));
            Assert.DoesNotContain(view.Descendants(), e => e.Attributes().Any(a =>
                (a.Name.LocalName is "CardArt.Splash" or "CardArt.Glow" && a.Value.Contains("PageHero", StringComparison.Ordinal))
                || (a.Name.LocalName == "Name" && a.Value.StartsWith("PageHero", StringComparison.Ordinal))));

            var template = Load(theme).Descendants().Single(e => e.Name.LocalName is "ControlTemplate" && e.Ancestors().Any(a => (string?)a.Attribute("TargetType") == "c:PageBanner"));
            XElement Part(string name) => template.Descendants().Single(e => e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == name));
            var box = Part("PART_ArtBox");
            Assert.Equal("0.9", (string?)box.Attribute("Opacity"));
            Assert.Equal("{StaticResource BannerArtFade}", (string?)box.Attribute("OpacityMask"));
            var strength = Assert.Single(box.Elements());
            Assert.Contains("PageBanner.HeroStrength", (string?)strength.Attribute("Opacity"), StringComparison.Ordinal);
            foreach (var slot in new[] { "A", "B" })
            {
                Assert.Equal(strength, Part("PART_Art" + slot).Parent!.Parent);
                Assert.Equal("0.5", (string?)Part("PART_Glow" + slot).Parent!.Attribute("Opacity"));
                Assert.Equal(strength, Part("PART_Glow" + slot).Parent!.Parent);
            }
        }

        foreach (var gone in new[] { "src/Hearthpulse.App/Main/MainWindow.PageHero.cs", "src/Hearthpulse.UI/Main/MainView.PageHero.cs" })
        {
            Assert.False(File.Exists(Path.Combine(RepoFiles.Root, gone)), gone + " is gone: the banner swaps its own hero");
        }
    }

    private static XElement Load(string relative) => XDocument.Load(Path.Combine(RepoFiles.Root, relative)).Root!;
}
