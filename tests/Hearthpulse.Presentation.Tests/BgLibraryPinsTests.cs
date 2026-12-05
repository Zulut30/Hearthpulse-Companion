using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The hub's Library in both hosts (owner, 2026-12-05): tier 7 is in the tier row (faded while the lobby does not reach
/// it, its minions still browsable), a minion's pin keeps it on top of the list whatever the tier on show, the pin is
/// saved in the settings, and the tavern marks a pinned minion Bob offers.
/// </summary>
public sealed class BgLibraryPinsTests : IDisposable
{
    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
        [
          {"id":"BG_BEAST_1","dbfId":11,"name":"Beast 1","type":"MINION","races":["BEAST"],"techLevel":1,"isBattlegroundsPoolMinion":true},
          {"id":"BG_BEAST_3","dbfId":13,"name":"Beast 3","type":"MINION","races":["BEAST"],"techLevel":3,"isBattlegroundsPoolMinion":true},
          {"id":"BG_DEMON_1","dbfId":21,"name":"Demon 1","type":"MINION","races":["DEMON"],"techLevel":1,"isBattlegroundsPoolMinion":true},
          {"id":"BG_MURLOC_1","dbfId":31,"name":"Murloc 1","type":"MINION","races":["MURLOC"],"techLevel":1,"isBattlegroundsPoolMinion":true},
          {"id":"BG_SEVEN","dbfId":71,"name":"Seven","type":"MINION","races":["BEAST"],"techLevel":7,"isBattlegroundsPoolMinion":true}
        ]
        """)));

    private readonly AppSettings _settings = new() { PickHints = PickHints.StatsOnly };

    private static BattlegroundsView View(int maxTier = 6, IReadOnlyList<BgMinion>? shop = null, IReadOnlyList<ShopPick>? advice = null) =>
        new BattlegroundsView(6, 3, maxTier, "HERO_ME", 30, 0, 1, false, false, false, [], ["BEAST", "DEMON", "PIRATE", "UNDEAD", "NAGA"], true,
            [], [], [], [], null, 0, shop ?? [], [])
        {
            ShopAdvice = advice ?? [],
        };

    private void Show(dynamic model, BattlegroundsView view) =>
        model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true, HearthstoneRunning = true }, Cards, _settings, null);

    private dynamic Model(bool wpf, BattlegroundsView view)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        Show(model, view);
        return model;
    }

    private static List<dynamic> Groups(object model) => ((IEnumerable<dynamic>)((dynamic)model).Browser).ToList();

    private static List<string> Ids(object group) => ((IEnumerable<dynamic>)((dynamic)group).Cards).Select(c => (string)c.CardId).ToList();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tier_seven_is_in_the_row_faded_until_the_lobby_reaches_it_and_its_minions_show(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View());
        model.HubOnLibrary = true;

        var tabs = ((IEnumerable<dynamic>)model.Tiers).ToList();
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], tabs.Select(t => (int)t.Tier));
        Assert.Equal([7], tabs.Where(t => (bool)t.Locked).Select(t => (int)t.Tier));
        Assert.Equal("Tier 7 isn't open in this lobby yet: its minions for reference", (string)tabs[6].Tip);

        model.SelectTier.Execute(7);
        Assert.Equal([7], (IEnumerable<int>)model.SelectedTiers);
        Assert.Equal(["BG_SEVEN"], Groups((object)model).SelectMany(g => Ids((object)g)));

        Show(model, View(maxTier: 7));
        Assert.DoesNotContain((IEnumerable<dynamic>)model.Tiers, t => (bool)t.Locked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_pinned_minion_stays_on_top_of_every_tier_and_is_saved(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View());
        var saves = 0;
        if (model is WpfOverlay w)
        {
            w.BgHubChanged += () => saves++;
        }
        else
        {
            ((AvaOverlay)model).BgHubChanged += () => saves++;
        }

        model.HubOnLibrary = true;
        saves = 0;
        var beast = Groups((object)model).Single(g => (string)g.Tribe == "BEAST");
        Assert.Equal(["BG_BEAST_3"], Ids((object)beast));
        var row = ((IEnumerable<dynamic>)beast.Cards).Single();
        Assert.True((bool)row.CanPin);
        Assert.False((bool)row.Pinned);
        Assert.Equal("Pin “Beast 3”", (string)row.PinTip);

        model.ToggleMinionPin.Execute("BG_SEVEN");
        model.ToggleMinionPin.Execute("BG_BEAST_3");
        Assert.Equal(["BG_SEVEN", "BG_BEAST_3"], _settings.PinnedBgMinions);
        Assert.Equal(2, saves);

        // The pinned group first, in pin order, with each minion's tier; the tier's own list marks the pin too.
        var groups = Groups((object)model);
        Assert.True((bool)groups[0].Pinned);
        Assert.Equal("Pinned", (string)groups[0].Title);
        Assert.Equal(["BG_SEVEN", "BG_BEAST_3"], Ids((object)groups[0]));
        Assert.Equal([7, 3], ((IEnumerable<dynamic>)groups[0].Cards).Select(c => (int)c.Tier));
        Assert.True(((IEnumerable<dynamic>)groups[0].Cards).All(c => (bool)c.Pinned && (bool)c.ShowsTier));
        // The flat list the view draws opens with the pinned group's head (QA P2, Q6).
        var top = ((IEnumerable<object>)model.BrowserLines).First();
        Assert.Equal("BrowserHead", top.GetType().Name);
        Assert.True((bool)((dynamic)top).Pinned && (bool)((dynamic)top).First);
        Assert.Equal(2, (int)((dynamic)top).Count);
        var tierRow = ((IEnumerable<dynamic>)groups.Single(g => (string)g.Tribe == "BEAST").Cards).Single();
        Assert.True((bool)tierRow.Pinned);
        Assert.False((bool)tierRow.ShowsTier);
        Assert.Equal("Unpin “Beast 3”", (string)tierRow.PinTip);

        // Another tier and a tribe filter keep the pinned group.
        model.SelectTier.Execute(1);
        model.SelectTribe.Execute("DEMON");
        Assert.Equal(["BG_SEVEN", "BG_BEAST_3"], Ids((object)Groups((object)model)[0]));
        Assert.Equal(["BG_DEMON_1"], Ids((object)Groups((object)model)[1]));

        // Unpinned, it leaves the group; with none left there is no group.
        model.ToggleMinionPin.Execute("BG_SEVEN");
        model.ToggleMinionPin.Execute("BG_BEAST_3");
        Assert.Empty(_settings.PinnedBgMinions);
        Assert.DoesNotContain(Groups((object)model), g => (bool)g.Pinned);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Pins_from_the_settings_list_only_the_lobbys_minions_and_follow_the_language(bool wpf)
    {
        _settings.PinnedBgMinions = ["BG_MURLOC_1", "BG_BEAST_1"];
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = Model(wpf, View());
        model.HubOnLibrary = true;

        // Murlocs are not in this lobby: Bob cannot offer that pin, so it is not listed (and stays pinned).
        Assert.Equal(["BG_BEAST_1"], Ids((object)Groups((object)model)[0]));
        Assert.Equal("Закреплённые", (string)Groups((object)model)[0].Title);
        Assert.Equal(["BG_MURLOC_1", "BG_BEAST_1"], _settings.PinnedBgMinions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_tavern_marks_a_pinned_minion_bob_offers(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        _settings.PinnedBgMinions = ["BG_BEAST_3"];
        BgMinion[] shop = [new("BG_DEMON_1", "Demon 1", 2, 2, false, 1, []), new("BG_BEAST_3", "Beast 3", 3, 3, false, 3, [])];
        ShopPick[] advice = [new("BG_DEMON_1", "Demon 1", 1, 40, string.Empty, false, 0), new("BG_BEAST_3", "Beast 3", 3, 40, string.Empty, false, 1)];
        var model = Model(wpf, View(shop: shop, advice: advice));

        var badge = ((IEnumerable<dynamic>)model.ShopBadges).Single();
        Assert.True((bool)badge.Strategy);
        Assert.Equal("Pinned", (string)badge.Label);
        Assert.Equal("Pinned in the Library", (string)badge.Tip);
        var glow = ((IEnumerable<dynamic>)model.ShopGlows).Single();
        Assert.True((bool)glow.Strategy);
        Assert.False((bool)glow.Triple);
        Assert.Equal((double)badge.Left + (WpfOverlay.ShopMinionPitch / 2), (double)glow.Left + (WpfOverlay.TripleGlowWidth / 2), 3);

        // Unpinned from the Library, the mark goes at once.
        model.ToggleMinionPin.Execute("BG_BEAST_3");
        Assert.Empty((IEnumerable<dynamic>)model.ShopBadges);
        Assert.Empty((IEnumerable<dynamic>)model.ShopGlows);
    }

    /// <summary>
    /// The markup in both UIs: each minion row has the pin bound to <c>ToggleMinionPin</c>; the tier shields stay
    /// pressable (tier 7 browses while faded); "yours" is not drawn in the accent, which marks only the tier on show.
    /// </summary>
    [Fact]
    public void Both_uis_give_each_minion_row_a_pin_and_keep_faded_tiers_pressable()
    {
        foreach (var panel in new[] { "src/Hearthpulse.App/Overlay/BgHubPanel.xaml", "src/Hearthpulse.UI/Overlay/BgHubPanel.axaml" })
        {
            var hub = BgPoolPanelTests.Markup(panel);
            var values = hub.Descendants().SelectMany(e => e.Attributes()).Select(a => a.Value).ToList();
            Assert.Contains(values, v => v.Contains("ToggleMinionPin", StringComparison.Ordinal));
            Assert.Contains("{Binding PinGlyph}", values);
            Assert.Contains("{Binding PinTip}", values);
            Assert.DoesNotContain(values, v => v.Contains("!Locked", StringComparison.Ordinal));
            Assert.DoesNotContain(hub.Descendants().Where(e => e.Name.LocalName == "Setter"), s => (string?)s.Attribute("Property") == "IsEnabled");
            var now = hub.Descendants().Single(e => (string?)e.Attribute("Text") == "{i:Loc Overlay.BgHub.TierNow}");
            Assert.NotEqual("{StaticResource Accent}", (string?)now.Attribute("Foreground"));
        }
    }
}
