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
        Assert.Equal("0,0,0,24", (string?)banner.Attribute("Margin"));

        // The page's panel: the back button first, then (the match waits for its replay: a loading line, then the loaded
        // part) the banner as the first thing shown.
        var page = root.Elements().Single(e => e.Name.LocalName == "StackPanel");
        var children = Significant(page).ToList();
        Assert.Equal("Button", children[0].Name.LocalName);
        Assert.Equal("{Binding Back}", (string?)children[0].Attribute("Command"));
        var first = children[1].Name.LocalName == "ContentControl" ? Significant(children[2]).First() : children[1];
        Assert.Same(banner, first);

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

        // The 56 portrait beside the old title is gone (the page's hero is the banner's art): the back button, the banner and
        // straight after it the deck's facts.
        var head = Significant(banner.Parent!).Take(3).ToList();
        Assert.Equal(["Button", "PageBanner"], head.Take(2).Select(e => e.Name.LocalName));
        Assert.Equal("{Binding Tiles}", (string?)head[2].Attribute("ItemsSource"));
        Assert.DoesNotContain(head.SelectMany(e => e.DescendantsAndSelf()), e => e.Attributes().Any(a => a.Name.LocalName == "CardArt.Portrait"));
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
