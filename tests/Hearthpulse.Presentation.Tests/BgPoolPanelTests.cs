using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The minion pool, the hub's "Library" tab ("bg-hub"), in both hosts: the lobby's minions of the tiers on show by tribe
/// (names only: no attack or health); the tier shields and the tribe chips in its head choose any number of each.
/// </summary>
public sealed class BgPoolPanelTests : IDisposable
{
    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static BattlegroundsView View(IReadOnlyList<string> races, bool heroPick = false, int tier = 4, int turn = 6) =>
        new(heroPick ? 0 : turn, tier, 6, heroPick ? null : "TB_BaconShop_HERO_72", 30, 0, 1, false, false, heroPick, [], races, true, [], [], [], [], null, 0, [], []);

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

    private static readonly string[] FiveTribes = ["DEMON", "MURLOC", "BEAST", "UNDEAD", "PIRATE"];

    private static List<dynamic> Groups(object model) => ((IEnumerable<dynamic>)((dynamic)model).Browser).ToList();

    private static List<string> Ids(object group) => ((IEnumerable<dynamic>)((dynamic)group).Cards).Select(c => (string)c.CardId).ToList();

    private static int[] Lit(object model) => [.. ((IEnumerable<dynamic>)((dynamic)model).Tiers).Where(t => (bool)t.IsSelected).Select(t => (int)t.Tier)];

    private static string[] LitChips(object model) => [.. ((IEnumerable<dynamic>)((dynamic)model).TribeChips).Where(c => (bool)c.Selected).Select(c => (string)c.Key)];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_tier_shows_the_lobbys_minions_of_that_tier_by_tribe(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(["DEMON", "BEAST", "NAGA"]));

        model.SelectTier.Execute(1);
        Assert.True((bool)model.ShowBgHub && (bool)model.HubOnLibrary);
        var groups = Groups((object)model);
        // The lobby's tribes in the game's order, then the minions of every tribe, then the neutral ones; Naga has none on 1.
        Assert.Equal(["DEMON", "BEAST", "ALL", string.Empty], groups.Select(g => (string)g.Tribe));
        Assert.Equal(["Demons", "Beasts", "All tribes", "Neutral"], groups.Select(g => (string)g.Title));
        Assert.Equal([true, true, true, false], groups.Select(g => (bool)g.HasTribe));
        Assert.Equal(["BG_DEMON_0", "BG_DEMON_3"], Ids((object)groups[0]));
        // One tier: the rows carry no shield of their own.
        Assert.DoesNotContain(groups.SelectMany(g => (IEnumerable<dynamic>)g.Cards), c => (bool)c.ShowsTier);
        // No minion of a tribe outside the lobby.
        Assert.DoesNotContain(groups, g => (string)g.Tribe == "MURLOC");

        // The shields: the tier on show lit, the player's own (4) named in its tooltip.
        var tabs = ((IEnumerable<dynamic>)model.Tiers).ToList();
        Assert.Equal([1, 2, 3, 4, 5, 6], tabs.Select(t => (int)t.Tier));
        Assert.Equal(["Tier 1", "Tier 2", "Tier 3", "Tier 4", "Tier 5", "Tier 6"], tabs.Select(t => (string)t.Name));
        Assert.Equal([1], Lit((object)model));
        Assert.True((bool)tabs[3].IsCurrent);
        Assert.Equal("Tier 4, yours", (string)tabs[3].Tip);
        Assert.Equal(string.Empty, (string)tabs[0].Tip);

        // SelectTier shows exactly that tier, also when pressed again.
        model.SelectTier.Execute(1);
        Assert.Equal([1], (IEnumerable<int>)model.SelectedTiers);

        Loc.Instance.SetLanguage(Loc.Russian);
        Show(model, View(["DEMON", "BEAST", "NAGA"]));
        Assert.Equal("Уровень 4 — ваш", (string)((IEnumerable<dynamic>)model.Tiers).ElementAt(3).Tip);
    }

    /// <summary>
    /// AC8 (task 2026-12-05): the shields add and take off tiers with a plain click; every row then carries its tier's
    /// shield, a group is ordered by tier and then by name, and the last tier on show cannot be taken off.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Shields_add_and_remove_tiers_and_the_last_one_stays(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(FiveTribes, tier: 2));
        model.HubOnLibrary = true;
        Assert.Equal([2], Lit((object)model));

        model.ShowHubTier.Execute(3);
        model.ShowHubTier.Execute(1);
        Assert.Equal([1, 2, 3], (IEnumerable<int>)model.SelectedTiers);
        Assert.Equal([1, 2, 3], Lit((object)model));
        var demons = Groups((object)model).Single(g => (string)g.Tribe == "DEMON");
        // Tier first, then name: DEMON 0 and 3 on tier 1, 1 and 4 on tier 2, 2 on tier 3.
        Assert.Equal(["BG_DEMON_0", "BG_DEMON_3", "BG_DEMON_1", "BG_DEMON_4", "BG_DEMON_2"], Ids((object)demons));
        Assert.Equal([1, 1, 2, 2, 3], ((IEnumerable<dynamic>)demons.Cards).Select(c => (int)c.Tier));
        Assert.True(((IEnumerable<dynamic>)demons.Cards).All(c => (bool)c.ShowsTier));
        // The view draws the groups as one flat list it virtualizes: each group's head, then its lines.
        var lines = ((IEnumerable<object>)model.BrowserLines).ToList();
        Assert.Equal(Groups((object)model).Sum(g => Ids((object)g).Count + 1), lines.Count);
        Assert.True((bool)((dynamic)lines[0]).First);
        Assert.Equal(Ids((object)demons), lines.SkipWhile(l => l.GetType().Name != "BrowserHead" || (string)((dynamic)l).Tribe != "DEMON")
            .Skip(1).TakeWhile(l => l.GetType().Name == "BrowserLine").Select(l => (string)((dynamic)l).Card.CardId));
        // A tribe of the lobby keeps its group: Naga (not in the lobby) never shows.
        Assert.Equal(["DEMON", "MURLOC", "BEAST", "UNDEAD", "PIRATE", "ALL", string.Empty], Groups((object)model).Select(g => (string)g.Tribe));

        model.ShowHubTier.Execute(3);
        Assert.Equal([1, 2], Lit((object)model));
        model.ShowHubTier.Execute(1);
        Assert.Equal([2], Lit((object)model));
        // The only tier on show stays, and the list has no shields again.
        model.ShowHubTier.Execute(2);
        Assert.Equal([2], (IEnumerable<int>)model.SelectedTiers);
        Assert.Equal([2], Lit((object)model));
        Assert.DoesNotContain(Groups((object)model).SelectMany(g => (IEnumerable<dynamic>)g.Cards), c => (bool)c.ShowsTier);
        Assert.Equal(string.Empty, (string)model.HubTierHint);
    }

    /// <summary>
    /// The flat list the view virtualizes changes in place: another tier keeps the list and the lines that stay, so the
    /// view keeps their rows (review of P2, m1: rebuilding every row of seven tiers took about half a second a click).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Another_tier_keeps_the_lines_already_on_show(bool wpf)
    {
        var model = Model(wpf, View(FiveTribes, tier: 1));
        model.HubOnLibrary = true;
        model.ShowHubTier.Execute(2);
        var list = (object)model.BrowserLines;
        var before = ((IEnumerable<object>)model.BrowserLines).ToList();

        model.ShowHubTier.Execute(3);
        var after = ((IEnumerable<object>)model.BrowserLines).ToList();
        Assert.Same(list, (object)model.BrowserLines);
        Assert.True(after.Count > before.Count);
        Assert.Equal("BG_DEMON_0", (string)((dynamic)after[1]).Card.CardId);
        Assert.Same(before[1], after[1]);

        // Each head counts the lines under it; only the first head has no gap above it (QA P2, Q6).
        var heads = after.Select((line, index) => (line, index)).Where(x => x.line.GetType().Name == "BrowserHead").ToList();
        Assert.NotEmpty(heads);
        foreach (var (head, index) in heads)
        {
            var under = after.Skip(index + 1).TakeWhile(l => l.GetType().Name == "BrowserLine").Count();
            Assert.Equal(under, (int)((dynamic)head).Count);
            Assert.Equal(index == 0, (bool)((dynamic)head).First);
        }
    }

    /// <summary>
    /// AC9: tribe chips add and take off tribes; "All" clears them, and so do every tribe of the lobby chosen one by one
    /// or the last one taken off. Chosen tribes list their groups and the minions of every tribe, no tavern spells.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tribe_chips_add_and_remove_tribes_and_all_of_them_is_all(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(FiveTribes, tier: 1));
        model.HubOnLibrary = true;
        Assert.Equal([string.Empty], LitChips((object)model));
        Assert.Equal(["All tribes", "Demons", "Murlocs", "Beasts", "Undead", "Pirates"], ((IEnumerable<dynamic>)model.TribeChips).Select(c => (string)c.Name));

        model.SelectTribe.Execute("MURLOC");
        model.SelectTribe.Execute("DEMON");
        Assert.Equal(["DEMON", "MURLOC"], LitChips((object)model));
        Assert.Equal(["DEMON", "MURLOC"], (IEnumerable<string>)model.SelectedTribes);
        Assert.Equal(["DEMON", "MURLOC", "ALL"], Groups((object)model).Select(g => (string)g.Tribe));

        model.SelectTribe.Execute(string.Empty);
        Assert.Equal([string.Empty], LitChips((object)model));
        Assert.Empty((IEnumerable<string>)model.SelectedTribes);

        foreach (var tribe in FiveTribes.Take(4))
        {
            model.SelectTribe.Execute(tribe);
        }

        Assert.Equal(4, LitChips((object)model).Length);
        model.SelectTribe.Execute("PIRATE");
        Assert.Equal([string.Empty], LitChips((object)model));
        Assert.Empty((IEnumerable<string>)model.SelectedTribes);

        model.SelectTribe.Execute("BEAST");
        model.SelectTribe.Execute("BEAST");
        Assert.Equal([string.Empty], LitChips((object)model));
        Assert.Contains(Groups((object)model), g => (string)g.Tribe == string.Empty);
    }

    /// <summary>
    /// AC10: the choice lives through turns and tab switches for the whole game; the next game's hero pick clears it and its
    /// Library opens on the player's tier; a tribe the new lobby lacks drops out.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_choice_lasts_the_game_and_the_next_one_starts_afresh(bool wpf)
    {
        var model = Model(wpf, View(FiveTribes, tier: 2));
        model.HubOnLibrary = true;
        model.ShowHubTier.Execute(3);
        model.SelectTribe.Execute("DEMON");
        model.SelectTribe.Execute("MURLOC");

        Show(model, View(FiveTribes, tier: 3, turn: 9));
        model.HubOnStrategies = true;
        model.HubOnLibrary = true;
        Assert.Equal([2, 3], (IEnumerable<int>)model.SelectedTiers);
        Assert.Equal(["DEMON", "MURLOC"], (IEnumerable<string>)model.SelectedTribes);

        Assert.Equal(["DEMON", "MURLOC"], Groups((object)model).Select(g => (string)g.Tribe));

        // A lobby without murlocs keeps the demons only, and the list follows it.
        Show(model, View(["DEMON", "BEAST", "UNDEAD", "PIRATE", "QUILBOAR"], tier: 3, turn: 10));
        Assert.Equal(["DEMON"], (IEnumerable<string>)model.SelectedTribes);
        Assert.Equal(["DEMON"], LitChips((object)model));
        Assert.Equal(["DEMON"], Groups((object)model).Select(g => (string)g.Tribe));

        Show(model, View([], heroPick: true));
        Assert.False((bool)model.ShowBgHub);
        Assert.Empty((IEnumerable<int>)model.SelectedTiers);
        Assert.Empty((IEnumerable<string>)model.SelectedTribes);
        Show(model, View(FiveTribes, tier: 1));
        Assert.True((bool)model.HubOnLibrary);
        Assert.Equal([1], (IEnumerable<int>)model.SelectedTiers);
        Assert.Equal([string.Empty], LitChips((object)model));

        // The close command and SelectTier keep their meaning for the render scenes.
        model.SelectTier.Execute(3);
        Assert.Equal([3], (IEnumerable<int>)model.SelectedTiers);
        model.CloseBrowser.Execute(null);
        Assert.Empty((IEnumerable<int>)model.SelectedTiers);
        Assert.Empty((IEnumerable<dynamic>)model.Browser);
    }

    /// <summary>AC12: tiers with no minion of the chosen tribes say so in one line, in both languages; the list is empty.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tiers_without_minions_of_the_chosen_tribes_say_so(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(["DEMON", "BEAST", "NAGA"]));
        model.SelectTier.Execute(5);
        model.SelectTribe.Execute("NAGA");
        Assert.Empty((IEnumerable<dynamic>)model.Browser);
        Assert.Equal("No minions of the chosen tribes on the chosen tiers", (string)model.PoolEmptyText);

        Loc.Instance.SetLanguage(Loc.Russian);
        model.ShowHubTier.Execute(6);
        Assert.Equal("На выбранных уровнях нет существ выбранных рас", (string)model.PoolEmptyText);

        // Back on tier 1 an amalgam is of every tribe; a second tribe adds its group.
        model.SelectTier.Execute(1);
        Assert.Equal(["ALL"], Groups((object)model).Select(g => (string)g.Tribe));
        model.SelectTribe.Execute("BEAST");
        Assert.Equal(["BEAST", "ALL"], Groups((object)model).Select(g => (string)g.Tribe));
        Assert.Equal(string.Empty, (string)model.PoolEmptyText);
    }

    /// <summary>A minion of two tribes, one of each and two tavern spells (tier 2 "Spell B", tier 3 "Spell A").</summary>
    private static readonly CardDb Mixed = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
        [
          {"id":"BG_BEAST_DEMON","dbfId":1,"name":"Beast Demon","type":"MINION","races":["BEAST","DEMON"],"techLevel":2,"isBattlegroundsPoolMinion":true},
          {"id":"BG_BEAST_A","dbfId":2,"name":"Beast A","type":"MINION","races":["BEAST"],"techLevel":2,"isBattlegroundsPoolMinion":true},
          {"id":"BG_DEMON_A","dbfId":3,"name":"Demon A","type":"MINION","races":["DEMON"],"techLevel":2,"isBattlegroundsPoolMinion":true},
          {"id":"BG_SPELL_2","dbfId":4,"name":"Spell B","type":"BATTLEGROUND_SPELL","techLevel":2,"isBattlegroundsPoolSpell":true},
          {"id":"BG_SPELL_3","dbfId":5,"name":"Spell A","type":"BATTLEGROUND_SPELL","techLevel":3,"isBattlegroundsPoolSpell":true}
        ]
        """)));

    private dynamic MixedModel(bool wpf, IReadOnlyList<string> races)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        ShowMixed(model, races);
        return model;
    }

    private void ShowMixed(object model, IReadOnlyList<string> races) =>
        ((dynamic)model).Update(LiveSnapshot.Empty with { Battlegrounds = View(races, tier: 2), InGame = true }, Mixed, _settings, null);

    /// <summary>
    /// A minion of two tribes is listed once: under its first tribe the lobby has, and with only its other tribe chosen,
    /// under that one (QA P2, Q2).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_minion_of_two_tribes_is_listed_once_under_the_tribe_on_show(bool wpf)
    {
        var model = MixedModel(wpf, ["BEAST", "DEMON", "MURLOC"]);
        model.HubOnLibrary = true;
        var groups = Groups((object)model);
        Assert.Equal(["BEAST", "DEMON"], groups.Select(g => (string)g.Tribe).Take(2));
        Assert.Equal(["BG_BEAST_A", "BG_BEAST_DEMON"], Ids((object)groups[0]));
        Assert.Equal(1, groups.Sum(g => Ids((object)g).Count(id => id == "BG_BEAST_DEMON")));

        model.SelectTribe.Execute("DEMON");
        groups = Groups((object)model);
        Assert.Equal(["DEMON"], groups.Select(g => (string)g.Tribe));
        Assert.Equal(["BG_BEAST_DEMON", "BG_DEMON_A"], Ids((object)groups[0]));
    }

    /// <summary>Tavern spells of several tiers carry their tier's shield and are ordered by tier, then name (QA P2, Q3).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tavern_spells_of_several_tiers_carry_their_tier(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = MixedModel(wpf, ["BEAST", "DEMON", "MURLOC"]);
        model.HubOnLibrary = true;
        model.ShowHubTier.Execute(3);
        var spells = Groups((object)model).Single(g => (string)g.Title == "Tavern spells");
        Assert.Equal(["BG_SPELL_2", "BG_SPELL_3"], Ids((object)spells));
        Assert.Equal([2, 3], ((IEnumerable<dynamic>)spells.Cards).Select(c => (int)c.Tier));
        Assert.True(((IEnumerable<dynamic>)spells.Cards).All(c => (bool)c.ShowsTier && !(bool)c.CanPin));

        model.ShowHubTier.Execute(2);
        spells = Groups((object)model).Single(g => (string)g.Title == "Tavern spells");
        Assert.Equal(["BG_SPELL_3"], Ids((object)spells));
        Assert.False((bool)((IEnumerable<dynamic>)spells.Cards).Single().ShowsTier);
    }

    /// <summary>The open Library follows the lobby's tribes when they arrive after it opened (QA P2, Q4).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_list_follows_the_lobbys_tribes_when_they_arrive(bool wpf)
    {
        var model = MixedModel(wpf, []);
        model.HubOnLibrary = true;
        // Unknown lobby: every tribe of the pool, in key order.
        Assert.Equal(["BEAST", "DEMON"], Groups((object)model).Where(g => (string)g.Tribe != string.Empty).Select(g => (string)g.Tribe));

        ShowMixed((object)model, ["DEMON", "BEAST", "MURLOC"]);
        var groups = Groups((object)model).Where(g => (string)g.Tribe != string.Empty).ToList();
        Assert.Equal(["DEMON", "BEAST"], groups.Select(g => (string)g.Tribe));
        Assert.Equal(["BG_DEMON_A"], Ids((object)groups[0]));
        Assert.Equal(["BG_BEAST_A", "BG_BEAST_DEMON"], Ids((object)groups[1]));
    }

    /// <summary>
    /// The pool lives in the hub's "Library" tab ("bg-hub"): the same card in both UIs - 272 wide folded and open, rounded
    /// at the bottom only, its dropped panel at most 559 high (600 with the strip), no list of a fixed height - with its
    /// rows bound to the pool's groups (no attack or health), and named slots StrategiesHost and TimewarpHost.
    /// </summary>
    [Fact]
    public void Both_uis_show_the_pool_in_a_272_card_without_attack_and_health()
    {
        foreach (var panel in new[] { "src/Hearthpulse.App/Overlay/BgHubPanel.xaml", "src/Hearthpulse.UI/Overlay/BgHubPanel.axaml" })
        {
            var hub = Markup(panel);
            Assert.Equal("0,0,8,8", (string?)Named(hub, "HubCard").Attribute("CornerRadius"));
            Assert.Equal(272, Number(Named(hub, "HubCard"), "Width"));
            Assert.Equal(559, Number(Named(hub, "OpenPanel"), "MaxHeight"));
            Assert.Null(Named(hub, "OpenPanel").Attribute("MinWidth"));
            Assert.DoesNotContain(hub.Descendants(), e => e.Name.LocalName == "ScrollViewer" && e.Attribute("MaxHeight") is not null);
            Assert.Equal("12,10,12,12", (string?)Named(hub, "StrategiesHost").Attribute("Margin"));
            Assert.Equal("ContentControl", Named(hub, "TimewarpHost").Name.LocalName);
            var bindings = hub.Descendants().SelectMany(e => e.Attributes()).Select(a => a.Value).ToList();
            Assert.Contains("{Binding BrowserLines}", bindings);
            Assert.DoesNotContain(bindings, b => b.Contains("Binding Attack", StringComparison.Ordinal) || b.Contains("Binding Health", StringComparison.Ordinal));
            // The shields and chips are toggles whose state is the view model's (AC11).
            var toggles = hub.Descendants().Where(e => e.Name.LocalName == "ChoiceToggle").ToList();
            Assert.Equal(["{Binding IsSelected, Mode=OneWay}", "{Binding Selected, Mode=OneWay}"], toggles.Select(t => (string?)t.Attribute("IsChecked")));
            Assert.All(toggles, t => Assert.Equal("{Binding Name}", t.Attributes().Single(a => a.Name.LocalName == "AutomationProperties.Name").Value));
        }

        foreach (var panel in new[] { "src/Hearthpulse.App/Overlay/BgTimewarpPanel.xaml", "src/Hearthpulse.UI/Overlay/BgTimewarpPanel.axaml" })
        {
            var timewarp = Markup(panel);
            Assert.Null(Named(timewarp, "TimewarpCard").Attribute("Width"));
            Assert.DoesNotContain(timewarp.Descendants(), e => e.Name.LocalName == "ScrollViewer" && e.Attribute("MaxHeight") is not null);
        }

        static XElement Named(XElement root, string name) =>
            root.Descendants().Single(e => (string?)e.Attribute(XName.Get("Name", Xaml)) == name || (string?)e.Attribute("Name") == name);
    }

    private const string Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static double Number(XElement e, string attribute) => double.Parse((string)e.Attribute(attribute)!, CultureInfo.InvariantCulture);

    /// <summary>
    /// A view file of the repository, found above this source file: the build output may sit outside the checkout
    /// (<c>--artifacts-path</c>), where a search from <see cref="AppContext.BaseDirectory"/> finds no solution.
    /// </summary>
    internal static XElement Markup(string path, [CallerFilePath] string source = "")
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(source)!);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Hearthpulse.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return XDocument.Load(Path.Combine(dir!.FullName, path)).Root!;
    }
}
