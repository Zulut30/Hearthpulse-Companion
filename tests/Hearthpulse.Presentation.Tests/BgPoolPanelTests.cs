using System.Globalization;
using System.Xml.Linq;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The minion pool, the hub's "Tiers" tab ("bg-hub"), in both hosts: a tier opens it with the lobby's minions of that tier
/// by tribe, the tiers and the tribe filter live in its head, and the bar no longer opens a list under itself.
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
        Assert.True((bool)model.ShowBgHub && (bool)model.PoolOpen);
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
        Assert.False((bool)model.PoolOpen);

        model.SelectTier.Execute(3);
        model.CloseBrowser.Execute(null);
        Assert.False((bool)model.PoolOpen);
        Assert.Empty((IEnumerable<dynamic>)model.Browser);

        // The next game opens at the player's tier, not the tier shown last time.
        model.SelectTier.Execute(6);
        Show(model, View([], heroPick: true));
        Assert.False((bool)model.ShowBgHub || (bool)model.PoolOpen);
        Show(model, View(["BEAST"]));
        model.TogglePool.Execute(null);
        Assert.Equal(4, (int)model.SelectedTier);
    }

    /// <summary>
    /// Task 2026-12-04: the open "Tiers" tab always has one tier on show - the player's own until they pick another -
    /// a shield pressed again keeps it, and each minion carries its attack and health (a tavern spell none).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_tiers_tab_opens_on_the_players_tier_and_its_shields_keep_one_tier_on_show(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(["DEMON", "BEAST"]));
        Assert.Equal(4, (int)model.SelectedTier);
        Assert.True((bool)model.PoolOpen);
        Assert.Equal(string.Empty, (string)model.HubTierHint);
        Assert.Equal([4], ((IEnumerable<dynamic>)model.Tiers).Where(t => (bool)t.IsSelected).Select(t => (int)t.Tier));

        model.ShowHubTier.Execute(2);
        model.ShowHubTier.Execute(2);
        Assert.Equal(2, (int)model.SelectedTier);
        Assert.Equal([2], ((IEnumerable<dynamic>)model.Tiers).Where(t => (bool)t.IsSelected).Select(t => (int)t.Tier));
        Assert.True((bool)((IEnumerable<dynamic>)model.Tiers).ElementAt(3).IsCurrent);

        var demon = ((IEnumerable<dynamic>)((IEnumerable<dynamic>)model.Browser).First().Cards).First();
        Assert.Equal(("BG_DEMON_1", true, 3, 4), ((string)demon.CardId, (bool)demon.HasStats, (int)demon.Attack, (int)demon.Health));

        // Folded, nothing is chosen for the player; opened again, the tab is on the player's tier.
        model.ToggleHub.Execute(null);
        model.CloseBrowser.Execute(null);
        Assert.Equal(0, (int)model.SelectedTier);
        model.ToggleHub.Execute(null);
        Assert.Equal(4, (int)model.SelectedTier);
    }

    /// <summary>
    /// The pool lives in the hub's "Tiers" tab ("bg-hub", task P2a): the same 340-wide card in both UIs, its rows bound to
    /// the pool's groups, a slot named StrategiesHost for the strategies panel, and the bar has no list of its own.
    /// </summary>
    [Fact]
    public void Both_uis_show_the_pool_in_the_hubs_tiers_tab_and_the_bar_has_no_list_of_its_own()
    {
        foreach (var (panel, bar) in new[]
                 {
                     ("src/Hearthpulse.App/Overlay/BgHubPanel.xaml", "src/Hearthpulse.App/Overlay/BattlegroundsBarPanel.xaml"),
                     ("src/Hearthpulse.UI/Overlay/BgHubPanel.axaml", "src/Hearthpulse.UI/Overlay/BattlegroundsBarPanel.axaml"),
                 })
        {
            var hub = Markup(panel);
            Assert.Equal(340, Number(Named(hub, "HubCard"), "Width"));
            Assert.Equal("ContentControl", Named(hub, "StrategiesHost").Name.LocalName);
            Assert.Contains(hub.Descendants().SelectMany(e => e.Attributes()), a => a.Value == "{Binding Browser}");
            Assert.DoesNotContain(Markup(bar).Descendants().SelectMany(e => e.Attributes()), a => a.Value.Contains("Binding Browser", StringComparison.Ordinal));
        }

        static XElement Named(XElement root, string name) =>
            root.Descendants().Single(e => (string?)e.Attribute(XName.Get("Name", Xaml)) == name || (string?)e.Attribute("Name") == name);
    }
    private const string Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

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
