using System.Xml.Linq;

namespace Hearthpulse.Tests;

/// <summary>
/// The deck, match and card pages open on a PageBanner (TASK-2026-12-05-main-window-banner, P3, AC10), in both UIs: the
/// back button above it, then the banner with the page's title and line and its actions (the deck's rename pencil on an
/// opaque segment bar, the match's header bar); the card's facts in its content row; what used to stand beside the old
/// title (the deck's portrait, the gold rule) is gone, and the match's status and question come under the banner.
/// </summary>
public sealed class PageBannerDetailsTests
{
    public static TheoryData<string, string, string, string?> Pages => new()
    {
        { "src/Hearthpulse.App/Main/Decks/DeckDetailsView.xaml", "DeckBanner", "{Binding Name}", "{Binding Subtitle}" },
        { "src/Hearthpulse.UI/Main/Decks/DeckDetailsView.axaml", "DeckBanner", "{Binding Name}", "{Binding Subtitle}" },
        { "src/Hearthpulse.App/Main/Match/MatchView.xaml", "MatchBanner", "{Binding Header.Title}", "{Binding Header.Subtitle}" },
        { "src/Hearthpulse.UI/Main/Match/MatchView.axaml", "MatchBanner", "{Binding Header.Title}", "{Binding Header.Subtitle}" },
        { "src/Hearthpulse.App/Main/Cards/CardPageView.xaml", "CardBanner", "{Binding Name}", null },
        { "src/Hearthpulse.UI/Main/Cards/CardPageView.axaml", "CardBanner", "{Binding Name}", null },
    };

    [Theory]
    [MemberData(nameof(Pages))]
    public void The_page_starts_with_one_banner_under_the_back_button(string file, string name, string title, string? subtitle)
    {
        var root = Load(file);
        var banner = Assert.Single(root.Descendants(), e => e.Name.LocalName == "PageBanner");
        Assert.Equal(name, NameOf(banner));
        Assert.Equal(title, (string?)banner.Attribute("Title"));
        Assert.Equal(subtitle, (string?)banner.Attribute("Subtitle"));
        // A banner with KPI tiles rising onto its floor stands in a head grid, which keeps the 24 under it.
        var head = banner.Parent!.Name.LocalName == "Grid" ? banner.Parent : banner;
        Assert.Equal("0,0,0,24", (string?)head.Attribute("Margin"));

        // The page's panel: the back button first, then (the match waits for its replay: a loading line, then the loaded
        // part) the banner as the first thing shown.
        var page = root.Elements().Single(e => e.Name.LocalName == "StackPanel");
        var children = Significant(page).ToList();
        Assert.Equal("Button", children[0].Name.LocalName);
        Assert.Equal("{Binding Back}", (string?)children[0].Attribute("Command"));
        var first = children[1].Name.LocalName == "ContentControl" ? Significant(children[2]).First() : children[1];
        Assert.Same(head, first);

        // No old heading left: no title style, no gold rule, no Display title of its own.
        var text = root.ToString();
        foreach (var gone in new[] { "PageTitle", "pageTitle", "PageRule", "pageRule", "{StaticResource Display}", "\"display\"" })
        {
            Assert.DoesNotContain(gone, text, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(root.Descendants(), e => e.Name.LocalName == "Wave");
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Decks/DeckDetailsView.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Decks/DeckDetailsView.axaml")]
    public void The_deck_renames_from_the_banner_and_its_hero_is_the_art(string file)
    {
        var root = Load(file);
        var banner = root.Descendants().Single(e => e.Name.LocalName == "PageBanner");
        var bar = Actions(banner).Single();
        Assert.True((string?)bar.Attribute("Style") == "{StaticResource BannerSegmentBar}" || (string?)bar.Attribute("Classes") == "segmentBar banner", bar.ToString());
        var pencil = bar.Elements().Single();
        Assert.Equal("OnRename", (string?)pencil.Attribute("Click"));
        Assert.Contains(pencil.Attributes(), a => a.Name.LocalName == "AutomationProperties.Name" && a.Value == "{i:Loc Deck.Versions.Rename}");

        // The 56 portrait beside the old title is gone (the page's hero is the banner's art): the back button, then the
        // banner with the deck's key numbers as KPI tiles rising onto its floor, as on the Standard page.
        var grid = banner.Parent!;
        Assert.Equal("Grid", grid.Name.LocalName);
        Assert.Equal("Button", Significant(grid.Parent!).First().Name.LocalName);
        var overlap = Significant(grid).Skip(1).Single();
        Assert.True((string?)overlap.Attribute("Style") == "{DynamicResource BannerOverlap}" || (string?)overlap.Attribute("Classes") == "bannerOverlap", overlap.ToString());
        var tiles = Significant(overlap).Single();
        Assert.Equal("{Binding Tiles}", (string?)tiles.Attribute("ItemsSource"));
        Assert.True((string?)tiles.Attribute("Style") == "{StaticResource StatsTiles}" || (string?)tiles.Attribute("ItemTemplate") == "{StaticResource StatsTile}", tiles.ToString());
        Assert.DoesNotContain(grid.Descendants(), e => e.Attributes().Any(a => a.Name.LocalName == "CardArt.Portrait"));

        // One rename control on the page: the banner's pencil.
        Assert.Single(root.Descendants(), e => e.Attributes().Any(a => a.Value == "{i:Loc Deck.Versions.Rename}" && a.Name.LocalName == "AutomationProperties.Name"));
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Decks/DeckDetailsView.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Decks/DeckDetailsView.axaml")]
    public void The_deck_tables_share_one_card_headed_by_their_tabs(string file)
    {
        var root = Load(file);
        var card = root.Descendants().Single(e => NameOf(e) == "DeckTables");
        var head = Significant(Significant(card).Single()).First();
        var tabs = head.Descendants().Where(e => e.Name.LocalName == "RadioButton").Select(NameOf).ToList();
        Assert.Equal(["TabDeckMulligan", "TabDeckCards"], tabs);
        if (file.EndsWith(".axaml", StringComparison.Ordinal))
        {
            // Compact (420): the «Все столбцы» switch moves under the tabs instead of over them.
            Assert.Contains(head.Attributes(), a => a.Name.LocalName == "Tight.Below");
            Assert.All(head.Elements().Where(e => e.Name.LocalName == "CheckBox"), c => Assert.Null(c.Attributes().FirstOrDefault(a => a.Name.LocalName is "Grid.Column" or "Margin")));
        }

        // No second heading repeats the tab's name, and every card of the page keeps 24 under it.
        Assert.DoesNotContain(card.Descendants(), e => e.Name.LocalName == "Ornament");
        var cards = root.Descendants().Where(e => (string?)e.Attribute("Style") == "{StaticResource Card}" || ((string?)e.Attribute("Classes"))?.Split(' ').Contains("card") == true).ToList();
        Assert.All(cards.Where(c => c.Attribute("Margin") is not null), c => Assert.Equal("0,0,0,24", (string?)c.Attribute("Margin")));
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Pages/ConstructedPageView.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Pages/ConstructedPageView.axaml")]
    public void Your_decks_rows_have_no_meta_archetype_line(string file)
    {
        // Owner, 2026-12-07: «убери это» about the "Archetype · 53 % в мете" line under a deck's name.
        var text = File.ReadAllText(Path.Combine(RepoFiles.Root, file));
        Assert.DoesNotContain("{Binding Meta}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Main.Ct.MetaTip", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Match/MatchView.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Match/MatchView.axaml")]
    public void The_match_keeps_its_header_bar_in_the_banner_and_its_status_under_it(string file)
    {
        var root = Load(file);
        var banner = root.Descendants().Single(e => e.Name.LocalName == "PageBanner");
        var bar = Actions(banner).Single();
        Assert.True((string?)bar.Attribute("Style") == "{StaticResource HeaderActions}" || (string?)bar.Attribute("Classes") == "headerActions", bar.ToString());
        var actions = bar.Descendants().Where(e => e.Name.LocalName == "Button")
            .Select(b => (string?)b.Attribute("Click") ?? (string?)b.Attribute("Command")).ToList();
        Assert.Equal(["OnExportStep", "OnDeckImage", "{Binding ToggleHeaderStar}", "{Binding ShareHeader}", "{Binding ViewHeaderInBrowser}"], actions);

        // The status line and the "only copy" question come right after the banner, before the players' card.
        var after = Significant(banner.Parent!).SkipWhile(e => e != banner).Skip(1).Take(2).ToList();
        Assert.Contains(after[0].Attributes(), a => a.Value.StartsWith("{Binding HeaderStatus", StringComparison.Ordinal));
        Assert.Contains(after[1].Attributes(), a => a.Value.StartsWith("{Binding HeaderConfirming", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Cards/CardPageView.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Cards/CardPageView.axaml")]
    public void The_card_puts_its_facts_in_the_banner_and_the_card_under_it(string file)
    {
        var root = Load(file);
        var banner = root.Descendants().Single(e => e.Name.LocalName == "PageBanner");
        Assert.Empty(Actions(banner));
        var facts = Significant(banner).Single();
        Assert.Equal("{Binding Facts}", (string?)facts.Attribute("ItemsSource"));

        var next = Significant(banner.Parent!).SkipWhile(e => e != banner).Skip(1).First();
        Assert.Contains(next.Descendants(), e => NameOf(e) == "CardFrame");
        Assert.Contains(next.Descendants(), e => NameOf(e) == "CardText");
    }

    private static IEnumerable<XElement> Actions(XElement banner) =>
        banner.Elements().Where(e => e.Name.LocalName == "PageBanner.Actions").SelectMany(Significant);

    /// <summary>The children that are elements of the page, not property elements such as <c>Border.IsVisible</c>.</summary>
    private static IEnumerable<XElement> Significant(XElement parent) => parent.Elements().Where(e => !e.Name.LocalName.Contains('.', StringComparison.Ordinal));

    private static string? NameOf(XElement e) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Name")?.Value;

    private static XElement Load(string relative) => XDocument.Load(Path.Combine(RepoFiles.Root, relative)).Root!;
}
