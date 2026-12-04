using System.Globalization;
using System.Xml.Linq;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The minion pool, the hub's "Library" tab ("bg-hub"), in both hosts: a tier opens it with the lobby's minions of that
/// tier by tribe (names only: no attack or health), and the tiers and the tribe filter live in its head.
/// </summary>
public sealed class BgPoolPanelTests : IDisposable
{
    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static BattlegroundsView View(IReadOnlyList<string> races, bool heroPick = false) =>
        new(heroPick ? 0 : 6, 4, 6, heroPick ? null : "TB_BaconShop_HERO_72", 30, 0, 1, false, false, heroPick, [], races, true, [], [], [], [], null, 0, [], []);

    /// <summary>One settings object for the test, as the app has: the open tab is kept in it.</summary>
    private readonly AppSettings _settings = new();

    private void Show(dynamic model, BattlegroundsView view) =>
        model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true }, BgLobbyPanelTests.SeasonCards(), _settings, null);

    private dynamic Model(bool wpf, BattlegroundsView view)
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
        Assert.True((bool)model.ShowBgHub && (bool)model.HubOnLibrary);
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
        Assert.Equal(0, (int)model.SelectedTier);

        model.SelectTier.Execute(3);
        model.CloseBrowser.Execute(null);
        Assert.Equal(0, (int)model.SelectedTier);
        Assert.Empty((IEnumerable<dynamic>)model.Browser);

        // The next game opens at the player's tier, not the tier shown last time.
        model.SelectTier.Execute(6);
        Show(model, View([], heroPick: true));
        Assert.False((bool)model.ShowBgHub);
        Assert.Equal(0, (int)model.SelectedTier);
        Show(model, View(["BEAST"]));
        Assert.True((bool)model.HubOnLibrary);
        Assert.Equal(4, (int)model.SelectedTier);
    }

    /// <summary>
    /// Task 2026-12-04: the open "Library" tab always has one tier on show - the player's own until they pick another -
    /// a shield pressed again keeps it, and a minion is its card id and name only (the owner: no attack and health).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_library_opens_on_the_players_tier_and_its_shields_keep_one_tier_on_show(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(["DEMON", "BEAST"]));
        Assert.Equal(0, (int)model.SelectedTier);
        model.HubOnLibrary = true;
        Assert.Equal(4, (int)model.SelectedTier);
        Assert.Equal(string.Empty, (string)model.HubTierHint);
        Assert.Equal([4], ((IEnumerable<dynamic>)model.Tiers).Where(t => (bool)t.IsSelected).Select(t => (int)t.Tier));

        model.ShowHubTier.Execute(2);
        model.ShowHubTier.Execute(2);
        Assert.Equal(2, (int)model.SelectedTier);
        Assert.Equal([2], ((IEnumerable<dynamic>)model.Tiers).Where(t => (bool)t.IsSelected).Select(t => (int)t.Tier));
        Assert.True((bool)((IEnumerable<dynamic>)model.Tiers).ElementAt(3).IsCurrent);

        var demon = ((IEnumerable<dynamic>)((IEnumerable<dynamic>)model.Browser).First().Cards).First();
        Assert.Equal(("BG_DEMON_1", "DEMON 1"), ((string)demon.CardId, (string)demon.Name));
        Assert.Null(((object)demon).GetType().GetProperty("Attack"));

        // Folded, nothing is chosen for the player; opened again, the tab is on the player's tier.
        model.HubOnLibrary = false;
        model.CloseBrowser.Execute(null);
        Assert.Equal(0, (int)model.SelectedTier);
        model.HubOnLibrary = true;
        Assert.Equal(4, (int)model.SelectedTier);
    }

    /// <summary>
    /// The pool lives in the hub's "Library" tab ("bg-hub", task 2026-12-04): the same strip in both UIs - a card rounded at
    /// the bottom only, its dropped panel at least 340 wide - with its rows bound to the pool's groups (no attack or health),
    /// and named slots StrategiesHost and TimewarpHost for the strategies and Timewarped cards panels.
    /// </summary>
    [Fact]
    public void Both_uis_show_the_pool_in_the_hubs_library_tab_without_attack_and_health()
    {
        foreach (var panel in new[] { "src/Hearthpulse.App/Overlay/BgHubPanel.xaml", "src/Hearthpulse.UI/Overlay/BgHubPanel.axaml" })
        {
            var hub = Markup(panel);
            Assert.Equal("0,0,8,8", (string?)Named(hub, "HubCard").Attribute("CornerRadius"));
            Assert.Equal(340, Number(Named(hub, "OpenPanel"), "MinWidth"));
            Assert.Equal("ContentControl", Named(hub, "StrategiesHost").Name.LocalName);
            Assert.Equal("ContentControl", Named(hub, "TimewarpHost").Name.LocalName);
            var bindings = hub.Descendants().SelectMany(e => e.Attributes()).Select(a => a.Value).ToList();
            Assert.Contains("{Binding Browser}", bindings);
            Assert.DoesNotContain(bindings, b => b.Contains("Binding Attack", StringComparison.Ordinal) || b.Contains("Binding Health", StringComparison.Ordinal));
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
