using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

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
        Assert.Equal("2 strategies", (string)groups[0].Title);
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
        Assert.True((bool)pinned[0].ShowLetter);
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
