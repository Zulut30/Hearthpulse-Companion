using System.Globalization;
using System.Xml.Linq;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The minion pool in its own panel ("bg-minion-pool", AC3) in both hosts: a tier tab opens it with the lobby's minions of
/// that tier by tribe, the tabs and the tribe filter live in its head, the cards are 1.4 times the old size, and the bar
/// no longer opens a list under itself.
/// </summary>
public sealed class BgPoolPanelTests : IDisposable
{
    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static BattlegroundsView View(IReadOnlyList<string> races, bool heroPick = false) =>
        new(heroPick ? 0 : 6, 4, 6, heroPick ? null : "TB_BaconShop_HERO_72", 30, 0, 1, false, false, heroPick, [], races, true, [], [], [], [], null, 0, [], []);

    private static void Show(dynamic model, BattlegroundsView view) =>
        model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true }, BgBarTests.SeasonCards(), new AppSettings(), null);

    private static dynamic Model(bool wpf, BattlegroundsView view)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        Show(model, view);
        return model;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_tier_tab_shows_the_lobbys_minions_of_that_tier_by_tribe(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(["DEMON", "BEAST", "NAGA"]));

        model.SelectTier.Execute(1);
        Assert.True((bool)model.ShowMinionPool);
        var groups = ((IEnumerable<dynamic>)model.Browser).ToList();
        // The lobby's tribes in the game's order, then the minions of every tribe, then the neutral ones; Naga has none on 1.
        Assert.Equal(["DEMON", "BEAST", "ALL", string.Empty], groups.Select(g => (string)g.Tribe));
        Assert.Equal(["Demons", "Beasts", "All tribes", "Neutral"], groups.Select(g => (string)g.Title));
        Assert.Equal([true, true, true, false], groups.Select(g => (bool)g.HasTribe));
        Assert.Equal(["BG_DEMON_0", "BG_DEMON_3"], ((IEnumerable<dynamic>)groups[0].Cards).Select(c => (string)c.CardId));
        // No minion of a tribe outside the lobby.
        Assert.DoesNotContain(groups, g => (string)g.Tribe == "MURLOC");

        // The tabs: the tier on show filled, the player's own (4) ringed and named in its tooltip.
        var tabs = ((IEnumerable<dynamic>)model.Tiers).ToList();
        Assert.Equal([1, 2, 3, 4, 5, 6], tabs.Select(t => (int)t.Tier));
        Assert.Equal(["Tier 1", "Tier 2", "Tier 3", "Tier 4", "Tier 5", "Tier 6"], tabs.Select(t => (string)t.Name));
        Assert.True((bool)tabs[0].IsSelected);
        Assert.True((bool)tabs[3].IsCurrent);
        Assert.Equal("Tier 4, yours", (string)tabs[3].Tip);
        Assert.Equal(string.Empty, (string)tabs[0].Tip);

        // A tribe without minions on the tier says so (tier 5 has none of this pool's minions, not even an amalgam).
        model.SelectTier.Execute(5);
        model.SelectTribe.Execute("NAGA");
        Assert.Empty((IEnumerable<dynamic>)model.Browser);
        Assert.Equal("No minions of this tribe on tier 5", (string)model.PoolEmptyText);
        // Back on tier 1 the chosen tribe stays: an amalgam is of every tribe.
        model.SelectTier.Execute(1);
        Assert.Equal(["ALL"], ((IEnumerable<dynamic>)model.Browser).Select(g => (string)g.Tribe));
        model.SelectTribe.Execute("BEAST");
        Assert.Equal(["BEAST", "ALL"], ((IEnumerable<dynamic>)model.Browser).Select(g => (string)g.Tribe));
        Assert.Equal(string.Empty, (string)model.PoolEmptyText);

        Loc.Instance.SetLanguage(Loc.Russian);
        Show(model, View(["DEMON", "BEAST", "NAGA"]));
        Assert.Equal("Уровень 4 — ваш", (string)((IEnumerable<dynamic>)model.Tiers).ElementAt(3).Tip);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_close_button_the_same_tier_again_and_a_new_game_close_the_pool(bool wpf)
    {
        var model = Model(wpf, View(["BEAST"]));
        model.SelectTier.Execute(2);
        model.SelectTier.Execute(2);
        Assert.False((bool)model.ShowMinionPool);

        model.SelectTier.Execute(3);
        model.CloseBrowser.Execute(null);
        Assert.False((bool)model.ShowMinionPool);
        Assert.Empty((IEnumerable<dynamic>)model.Browser);

        // The next game opens at the player's tier, not the tier shown last time.
        model.SelectTier.Execute(6);
        Show(model, View([], heroPick: true));
        Assert.False((bool)model.ShowMinionPool || (bool)model.PoolOpen);
        Show(model, View(["BEAST"]));
        model.TogglePool.Execute(null);
        Assert.Equal(4, (int)model.SelectedTier);
    }

    /// <summary>The pool's cards at 120 x 182 (at least 1.4 times the old 84 x 116, AC3) and 84 x 127 compact, five a row.</summary>
    [Fact]
    public void Both_uis_draw_the_pool_cards_at_least_118_by_163_and_the_bar_has_no_list_of_its_own()
    {
        var wpfCard = Markup("src/Hearthpulse.App/Overlay/OverlayPanels.xaml").Descendants()
            .Single(e => e.Name.LocalName == "DataTemplate" && Key(e) == "BrowserCardTemplate");
        var root = wpfCard.Elements().First(e => e.Name.LocalName == "Grid");
        Assert.Equal((120.0, 182.0), (Number(root, "Width"), Number(root, "Height")));
        var compact = wpfCard.Descendants().Where(e => e.Name.LocalName == "Setter").ToDictionary(e => (string)e.Attribute("Property")!, e => double.Parse((string)e.Attribute("Value")!, CultureInfo.InvariantCulture));
        Assert.Equal((84.0, 127.0), (compact["Width"], compact["Height"]));

        var styles = Markup("src/Hearthpulse.UI/Overlay/OverlayPanelStyles.axaml").Elements().Where(e => e.Name.LocalName == "Style").ToList();
        double Ava(string selector, string property) => double.Parse((string)styles.Single(s => (string?)s.Attribute("Selector") == selector)
            .Elements().Single(e => (string?)e.Attribute("Property") == property).Attribute("Value")!, CultureInfo.InvariantCulture);
        Assert.Equal((120.0, 182.0), (Ava("Panel.poolCard", "Width"), Ava("Panel.poolCard", "Height")));
        Assert.Equal((84.0, 127.0), (Ava("o|MovablePanel.compact Panel.poolCard", "Width"), Ava("o|MovablePanel.compact Panel.poolCard", "Height")));

        foreach (var (panel, bar) in new[]
                 {
                     ("src/Hearthpulse.App/Overlay/BgMinionPoolPanel.xaml", "src/Hearthpulse.App/Overlay/BattlegroundsBarPanel.xaml"),
                     ("src/Hearthpulse.UI/Overlay/BgMinionPoolPanel.axaml", "src/Hearthpulse.UI/Overlay/BattlegroundsBarPanel.axaml"),
                 })
        {
            // Five cards and their margins (5 x 124), the 12 padding each side and a scroll bar fit in the panel's width.
            var width = Number(Markup(panel).Descendants().Single(e => (string?)e.Attribute(XName.Get("Name", Xaml)) == "PoolCard" || (string?)e.Attribute("Name") == "PoolCard"), "Width");
            Assert.InRange(width, (5 * 124) + 24 + 12, 700);
            Assert.DoesNotContain(Markup(bar).Descendants().SelectMany(e => e.Attributes()), a => a.Value.Contains("Binding Browser", StringComparison.Ordinal));
        }
    }

    private const string Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string? Key(XElement e) => (string?)e.Attribute(XName.Get("Key", Xaml));

    private static double Number(XElement e, string attribute) => double.Parse((string)e.Attribute(attribute)!, CultureInfo.InvariantCulture);

    internal static XElement Markup(string path)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Hearthpulse.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return XDocument.Load(Path.Combine(dir!.FullName, path)).Root!;
    }
}
