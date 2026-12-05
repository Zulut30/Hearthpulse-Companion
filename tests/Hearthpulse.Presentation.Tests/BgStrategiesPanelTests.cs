using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;
using Scene = Hearthpulse.App.Overlay.BgStrategiesScene;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The strategy tier list of the Battlegrounds hub and its marks in the tavern, in both compiled overlays: groups by tier
/// with the pinned strategies on top, comps the lobby cannot build left out (a pinned one kept with the reason), the pin
/// button writing the settings, and the pinned strategy's minions marked with a pin and a ring of their own next to the
/// triple's gold ring.
/// </summary>
public sealed class BgStrategiesPanelTests
{
    private static readonly IReadOnlyList<BgStrategy> Strategies =
    [
        Strategy("elementals", "S", ["BG_SHOP_1", "BG_SHOP_3"]),
        Strategy("beasts", "S", ["BG_SHOP_0"]),
        Strategy("demons", "A", ["BG_OTHER"]),
        Strategy("undead", "A", ["BG_UNDEAD"], BgStrategyBlock.Tribes),
        Strategy("rotated", "B", ["BG_GONE"], BgStrategyBlock.Pool),
    ];

    private static BgStrategy Strategy(string id, string tier, string[] core, BgStrategyBlock blocked = BgStrategyBlock.None) =>
        new(id, id, tier, "medium", ["ELEMENTAL"], core, [], null, "Turn 6", "Buy elementals", blocked);

    private static LiveSnapshot Game(params ShopPick[] advice) => LiveSnapshot.Empty with
    {
        InGame = true,
        HearthstoneRunning = true,
        Battlegrounds = new BattlegroundsView(6, 3, 6, "HERO_ME", 30, 0, 1, false, false, false, [], ["DEMON", "BEAST", "MURLOC", "QUILBOAR", "ELEMENTAL"], true,
            [], [], [], [], null, 0, [.. Enumerable.Range(0, 5).Select(i => new BgMinion($"BG_SHOP_{i}", $"Minion {i}", 2, 2, false, 2, []))], [])
        {
            Strategies = Strategies,
            ShopAdvice = advice,
        },
    };

    private static ShopPick Pick(int slot, string reason, int score = 50, bool best = false) => new($"BG_SHOP_{slot}", $"Minion {slot}", 2, score, reason, best, slot);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_list_groups_by_tier_and_keeps_pinned_strategies_on_top(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        model.Update(Game(), CardDb.Empty, settings, null);

        var groups = ((IEnumerable<dynamic>)model.StrategyGroups).ToList();
        Assert.Equal(["S", "A"], groups.Select(g => (string)g.Letter));
        Assert.Equal(["elementals", "beasts"], ((IEnumerable<dynamic>)groups[0].Rows).Select(r => (string)r.Id));
        Assert.Equal("Tier S", (string)groups[0].Title);
        Assert.Equal("2 strategies hidden: this lobby cannot build them", (string)model.StrategiesNote);
        Assert.True((bool)model.HasStrategies);

        // The pin writes the settings and tells the host; an undead pin this lobby cannot build stays on top, dimmed.
        var told = 0;
        if (wpf)
        {
            ((WpfOverlay)model).StrategyPinChanged += () => told++;
        }
        else
        {
            ((AvaOverlay)model).StrategyPinChanged += () => told++;
        }

        model.ToggleStrategyPin.Execute("elementals");
        model.ToggleStrategyPin.Execute("undead");
        Assert.Equal(["elementals", "undead"], settings.PinnedBgStrategies);
        Assert.Equal(2, told);
        groups = ((IEnumerable<dynamic>)model.StrategyGroups).ToList();
        Assert.True((bool)groups[0].Pinned);
        var pinned = ((IEnumerable<dynamic>)groups[0].Rows).ToList();
        Assert.Equal(["elementals", "undead"], pinned.Select(r => (string)r.Id));
        Assert.Equal("S", (string)pinned[0].Letter);
        Assert.Equal("Cannot be built in this lobby: its tribe is out", (string)pinned[1].Blocked);
        Assert.Equal("Unpin strategy “elementals”", (string)pinned[0].PinTip);
        Assert.Equal(["beasts"], ((IEnumerable<dynamic>)groups[1].Rows).Select(r => (string)r.Id));
        Assert.Equal("1 strategy hidden: this lobby cannot build it", (string)model.StrategiesNote);

        // A third pin lets the oldest go; pressing a pin again unpins.
        model.ToggleStrategyPin.Execute("beasts");
        Assert.Equal(["undead", "beasts"], settings.PinnedBgStrategies);
        model.ToggleStrategyPin.Execute("undead");
        Assert.Equal(["beasts"], settings.PinnedBgStrategies);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_press_on_a_strategy_opens_all_of_it_under_its_line_one_at_a_time(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        var game = Game();
        var view = game with
        {
            Battlegrounds = game.Battlegrounds! with
            {
                Strategies =
                [
                    new("apm", "Pirates - APM gold", "S", "easy", ["PIRATE"], ["C1", "C2", "C3", "C4", "C5"], ["A1"], 4.12, "Turn 6", "Buy pirates", BgStrategyBlock.None),
                    new("menagerie", "Menagerie", "A", string.Empty, [], ["C1"], [], null, null, null, BgStrategyBlock.None),
                ],
            },
        };
        model.Update(view, CardDb.Empty, settings, null);
        dynamic Row(string id) => ((IEnumerable<dynamic>)model.StrategyGroups).SelectMany(g => (IEnumerable<dynamic>)g.Rows).Single(r => (string)r.Id == id);

        // Closed: three portraits, the tribe icon (the mixed one for a strategy of no one tribe), the abbreviation and the
        // press in the tooltip.
        var apm = Row("apm");
        Assert.False((bool)apm.Expanded);
        Assert.Equal(3, ((IEnumerable<dynamic>)apm.Cards).Count());
        Assert.Equal(["PIRATE"], (IEnumerable<string>)apm.Tribes);
        Assert.Equal(["MIXED"], (IEnumerable<string>)Row("menagerie").Tribes);
        Assert.Contains("APM (actions per minute)", (string)apm.Tip, StringComparison.Ordinal);
        Assert.EndsWith("Click to open the whole strategy", (string)apm.Tip, StringComparison.Ordinal);
        Assert.Equal("Open strategy “Pirates - APM gold”", (string)apm.ToggleName);

        // Open: every card, the description, when to commit, what APM means; the tooltip steps aside.
        model.ToggleStrategyDetails.Execute("apm");
        apm = Row("apm");
        Assert.True((bool)apm.Expanded);
        Assert.Null((string?)apm.Tip);
        Assert.Equal("Close strategy “Pirates - APM gold”", (string)apm.ToggleName);
        Assert.Equal(["C1", "C2", "C3", "C4", "C5"], ((IEnumerable<dynamic>)apm.CoreCards).Select(c => (string)c.CardId));
        Assert.Equal(["A1"], ((IEnumerable<dynamic>)apm.AddonCards).Select(c => (string)c.CardId));
        Assert.StartsWith("Easy · place ", (string)apm.Summary, StringComparison.Ordinal);
        Assert.EndsWith(" · Pirate", (string)apm.Summary, StringComparison.Ordinal);
        Assert.Equal("Buy pirates", (string)apm.Description);
        Assert.Equal("When to commit: Turn 6", (string)apm.When);
        Assert.StartsWith("APM (actions per minute)", ((IEnumerable<string>)apm.Terms).Single(), StringComparison.Ordinal);

        // The pin works on an open strategy and keeps it open on top; another strategy opened closes it.
        model.ToggleStrategyPin.Execute("apm");
        Assert.Equal(["apm"], settings.PinnedBgStrategies);
        Assert.True((bool)Row("apm").Expanded);
        Assert.True((bool)Row("apm").Pinned);
        model.ToggleStrategyDetails.Execute("menagerie");
        Assert.False((bool)Row("apm").Expanded);
        Assert.True((bool)Row("menagerie").Expanded);
        model.ToggleStrategyDetails.Execute("menagerie");
        Assert.False((bool)Row("menagerie").Expanded);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_empty_list_says_why_in_one_line(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        var game = Game();
        LiveSnapshot With(bool duos, string? source) => game with { Battlegrounds = game.Battlegrounds! with { IsDuos = duos, MetaSource = source, Strategies = [] } };

        // No source line: the meta has not loaded, in either mode.
        model.Update(With(duos: false, source: null), CardDb.Empty, settings, null);
        Assert.False((bool)model.HasStrategies);
        Assert.Equal("Strategies didn't load: check your internet connection and restart Hearthpulse", (string)model.StrategiesNote);
        model.Update(With(duos: true, source: null), CardDb.Empty, settings, null);
        Assert.StartsWith("Strategies didn't load", (string)model.StrategiesNote, StringComparison.Ordinal);

        // Loaded and still empty: Duos has none; in Solo the list itself did not load.
        model.Update(With(duos: true, source: "Hearthpulse data"), CardDb.Empty, settings, null);
        Assert.Equal("Strategies are for Solo games only", (string)model.StrategiesNote);
        model.Update(With(duos: false, source: "Hearthpulse data"), CardDb.Empty, settings, null);
        Assert.StartsWith("Strategies didn't load", (string)model.StrategiesNote, StringComparison.Ordinal);

        // A list again: the note counts the strategies this lobby cannot build.
        model.Update(game, CardDb.Empty, settings, null);
        Assert.True((bool)model.HasStrategies);
        Assert.Equal("2 strategies hidden: this lobby cannot build them", (string)model.StrategiesNote);
    }

    [Fact]
    public void The_render_scene_takes_its_cards_from_the_loaded_pool_so_a_new_patch_keeps_its_list()
    {
        string[] tribes = ["UNDEAD", "ELEMENTAL", "QUILBOAR", "MURLOC", "BEAST", "MECHANICAL", "DEMON", "PIRATE", "DRAGON", "ABERRATION"];
        var json = "[" + string.Join(',', tribes.SelectMany((tribe, t) => Enumerable.Range(0, 6).Select(i =>
            $$"""{ "id": "BG99_{{tribe}}_{{i}}", "dbfId": {{(t * 10) + i + 1}}, "name": "{{tribe}} {{i}}", "type": "MINION", "races": ["{{tribe}}"], "techLevel": {{3 + (i % 4)}}, "isBattlegroundsPoolMinion": true }"""))) + "]";
        var cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));

        var view = Scene.Game(cards);
        var open = view.Strategies.Where(s => s.Blocked == BgStrategyBlock.None).Select(s => s.Tribes[0]).Distinct().Order();
        Assert.Equal(["BEAST", "DEMON", "ELEMENTAL", "MURLOC", "QUILBOAR"], open);
        Assert.All(view.Strategies.Where(s => s.Blocked != BgStrategyBlock.None), s => Assert.Equal(BgStrategyBlock.Tribes, s.Blocked));
        Assert.All(view.Strategies, s => Assert.Equal(4, s.CoreCardIds.Count));
        Assert.Equal(7, view.Shop.Count);
        Assert.Contains(view.Shop, m => view.Strategies.Single(s => s.Id == Scene.Elementals).CoreCardIds.Contains(m.CardId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_tavern_marks_the_pinned_strategys_minions_beside_the_triple_ring(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings { PickHints = PickHints.Highlight, PinnedBgStrategies = ["elementals"] };
        // Slot 1 a weak buy of the strategy (in "Mark the best" it would get no capsule), 3 a triple of the strategy,
        // 0 a triple of another, 2 the best buy.
        model.Update(Game(Pick(0, "Triple", 80), Pick(1, string.Empty, 5), Pick(2, "Best stats available", 90, best: true), Pick(3, "Triple", 70), Pick(4, string.Empty, 4)),
            CardDb.Empty, settings, null);

        var badges = ((IEnumerable<dynamic>)model.ShopBadges).ToList();
        var marked = badges.Where(b => (bool)b.Strategy).ToList();
        Assert.Equal(2, marked.Count);
        Assert.Contains(badges, b => (bool)b.Strategy && !(bool)b.Triple && ((string)b.Label).Contains("Strategy", StringComparison.Ordinal));
        Assert.Contains(badges, b => (bool)b.Strategy && (bool)b.Triple);
        Assert.Contains("Part of a pinned strategy", (string)marked[0].Tip, StringComparison.Ordinal);

        var rings = ((IEnumerable<dynamic>)model.ShopGlows).Select(g => ((bool)g.Triple, (bool)g.Strategy)).ToList();
        Assert.Equal([(true, false), (false, true), (true, true)], rings);

        // Unpinned: the marks go, the triple rings stay.
        settings.PinnedBgStrategies = [];
        model.Update(Game(Pick(0, "Triple", 80), Pick(1, string.Empty, 5), Pick(2, "Best stats available", 90, best: true), Pick(3, "Triple", 70), Pick(4, string.Empty, 4)),
            CardDb.Empty, settings, null);
        Assert.DoesNotContain((IEnumerable<dynamic>)model.ShopBadges, b => (bool)b.Strategy);
        Assert.Equal([(true, false), (true, false)], ((IEnumerable<dynamic>)model.ShopGlows).Select(g => ((bool)g.Triple, (bool)g.Strategy)));
    }
}
