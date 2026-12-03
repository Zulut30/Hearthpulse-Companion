using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The tavern row's capsules and the triple ring (overlay redesign, design section 6, task AC5, AC7, AC12) in both
/// compiled overlays: marks instead of words (dots for the copies, the board's tribe for a synergy, the flexed arm for
/// the best stats, the buyers' place), each capsule and ring centred on its minion's slot whatever the shop's size, the
/// ring only around a minion that makes a triple, and both gone with the minion or the shop that showed them.
/// </summary>
public sealed class BgShopBadgesTests
{
    private const string Elemental = "BG_ELEMENTAL";

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
        $$"""[{"id":"{{Elemental}}","dbfId":21,"name":"Elemental","type":"MINION","races":["ELEMENTAL"]}]""")));

    private static BgMinion Minion(int i) => new($"BG_SHOP_{i}", $"Minion {i}", 2, 2, Golden: false, TechLevel: 2, Keywords: []);

    /// <summary>A recruit turn with <paramref name="shop"/> minions and this advice, three elementals on the board.</summary>
    private static LiveSnapshot Shop(int shop, params ShopPick[] advice) => LiveSnapshot.Empty with
    {
        InGame = true,
        HearthstoneRunning = true,
        Battlegrounds = new BattlegroundsView(6, 3, 6, "HERO_ME", 30, 0, 1, false, false, false, [], ["DEMON", "BEAST", "MURLOC", "QUILBOAR", "ELEMENTAL"], true,
            [], [], [], [.. Enumerable.Range(0, 3).Select(_ => new BgMinion(Elemental, "Elemental", 2, 2, false, 1, []))], null, 0,
            [.. Enumerable.Range(0, shop).Select(Minion)], [])
        {
            ShopAdvice = advice,
        },
    };

    private static ShopPick Pick(int slot, string reason, int score = 50, bool best = false, double? placement = null) =>
        new($"BG_SHOP_{slot}", $"Minion {slot}", 2, score, reason, best, slot) { Placement = placement };

    /// <summary>The centre of card <paramref name="slot"/> of <paramref name="count"/> in the tavern row, in the row's units.</summary>
    private static double SlotCentre(int slot, int count) => (WpfOverlay.ShopRowWidth / 2) + ((slot - ((count - 1) / 2.0)) * 138);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Capsules_draw_the_marks_and_say_them_in_words(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(Shop(5,
                Pick(0, "Triple · Best stats available"),
                Pick(1, "Pair · Board synergy", placement: 4.12),
                Pick(2, "Board synergy"),
                Pick(3, "Best stats available", placement: 3.5),
                Pick(4, "Core · Fits tribe")),
            Cards, new AppSettings { PickHints = PickHints.StatsOnly }, null);

        var badges = ((IEnumerable<dynamic>)model.ShopBadges).ToList();
        var place = 4.12.ToString("0.00", System.Globalization.CultureInfo.CurrentCulture);
        // "Stats only": a capsule for each minion with a mark or a place; comp tags alone are no mark (slot 4 has none).
        Assert.Equal(4, badges.Count);
        Assert.Equal((2, true, string.Empty, false, false), ((int)badges[0].Copies, (bool)badges[0].Triple, (string)badges[0].Tribe, (bool)badges[0].BestStats, (bool)badges[0].Best));
        Assert.Equal((1, true, "ELEMENTAL", place, true), ((int)badges[1].Copies, (bool)badges[1].Pair, (string)badges[1].Tribe, (string)badges[1].Placement, (bool)badges[1].Divided));
        // Two tags are two marks on one capsule, not "Pair · Board synergy" as text; the words are its name and tooltip.
        Assert.Equal($"Pair · Board synergy · {place}", (string)badges[1].Label);
        Assert.Equal($"Pair: you already have one copy\nSynergy: fits your board's main tribe, Elemental\nPlayers who bought it placed {place} on average. Hearthpulse data", (string)badges[1].Tip);
        Assert.Equal("ELEMENTAL", (string)badges[2].Tribe);
        Assert.Equal("Triple: you have two copies, this one makes it golden", (string)badges[0].Tip);
        // The best stats only in "Mark the best"; a place alone is a capsule of its own, without a rule before it.
        Assert.False((bool)badges[3].BestStats);
        Assert.False((bool)badges[3].Divided);
        // Each capsule's slot is one step of the row wide and centred on its minion.
        Assert.Equal(new[] { SlotCentre(0, 5), SlotCentre(1, 5), SlotCentre(2, 5), SlotCentre(3, 5) }, badges.Select(b => (double)b.Left + 69));

        model.Update(Shop(5, Pick(0, "Triple · Best stats available", score: 90, best: true), Pick(3, "Best stats available", score: 45), Pick(4, "Pair", score: 10)),
            Cards, new AppSettings { PickHints = PickHints.Highlight }, null);
        badges = ((IEnumerable<dynamic>)model.ShopBadges).ToList();
        // "Mark the best": the best buy and the strong ones; the best one gold with its star.
        Assert.Equal(2, badges.Count);
        Assert.True((bool)badges[0].Best);
        Assert.StartsWith("Best buy · Triple", (string)badges[0].Label, StringComparison.Ordinal);
        Assert.Equal((false, true), ((bool)badges[1].Best, (bool)badges[1].BestStats));
    }

    /// <summary>AC12: the ring's slots from the shop advice with three, five and seven minions, centred on the minion's slot.</summary>
    [Theory]
    [InlineData(true, 3)]
    [InlineData(true, 5)]
    [InlineData(true, 7)]
    [InlineData(false, 3)]
    [InlineData(false, 5)]
    [InlineData(false, 7)]
    public void A_ring_stands_on_each_minion_that_makes_a_triple(bool wpf, int shop)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var last = shop - 1;
        model.Update(Shop(shop, Pick(0, "Triple"), Pick(1, "Pair"), Pick(last, "Triple · Board synergy")), Cards, new AppSettings(), null);

        var rings = ((IEnumerable<dynamic>)model.ShopGlows).Select(g => (double)g.Left + (WpfOverlay.TripleGlowWidth / 2)).ToList();
        Assert.Equal(2, rings.Count);
        Assert.Equal(SlotCentre(0, shop), rings[0], 6);
        Assert.Equal(SlotCentre(last, shop), rings[1], 6);
        var capsules = ((IEnumerable<dynamic>)model.ShopBadges).Select(b => (double)b.Left + 69).ToList();
        Assert.Equal([SlotCentre(0, shop), SlotCentre(1, shop), SlotCentre(last, shop)], capsules);
        Assert.True((bool)model.ShowShop);

        // Bought, or the tavern refreshed: the advice no longer has a triple, and the ring goes with it.
        model.Update(Shop(shop, Pick(1, "Pair")), Cards, new AppSettings(), null);
        Assert.Empty((IEnumerable<dynamic>)model.ShopGlows);
        // Combat: the row is hidden altogether.
        var combat = Shop(shop, Pick(0, "Triple"));
        model.Update(combat with { Battlegrounds = combat.Battlegrounds! with { InCombat = true } }, Cards, new AppSettings(), null);
        Assert.False((bool)model.ShowShop);
    }

    /// <summary>
    /// Settings, Overlay, Battlegrounds: "Triple glow in the tavern" (on by default) takes the rings away and leaves the
    /// capsules, which still show the triple's three dots; switched back on, the rings return on the same snapshot.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_triple_glow_switch_takes_only_the_rings_away(bool wpf)
    {
        Assert.True(new AppSettings().ShowTripleGlow);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var shop = Shop(5, Pick(0, "Triple"), Pick(4, "Pair"));

        model.Update(shop, Cards, new AppSettings { ShowTripleGlow = false }, null);
        Assert.Empty((IEnumerable<dynamic>)model.ShopGlows);
        Assert.Equal(new[] { 2, 1 }, ((IEnumerable<dynamic>)model.ShopBadges).Select(b => (int)b.Copies));
        Assert.True((bool)model.ShowShop);

        model.Update(shop, Cards, new AppSettings(), null);
        Assert.Equal(SlotCentre(0, 5), (double)Assert.Single((IEnumerable<dynamic>)model.ShopGlows).Left + (WpfOverlay.TripleGlowWidth / 2), 6);
    }

    /// <summary>
    /// The WPF capsule and ring templates built with data: a pair is two filled dots and a hollow one, a triple three gold
    /// dots and a gold edge, the place after a rule; the capsule takes the mouse for its tooltip, the ring never does.
    /// </summary>
    [Fact]
    public void Wpf_capsule_draws_the_dots_and_the_ring_lets_the_mouse_through() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var panels = new System.Windows.ResourceDictionary { Source = new Uri("/Hearthpulse;component/Overlay/OverlayPanels.xaml", UriKind.Relative) };
        var text = System.Windows.Application.Current.FindResource("Text");
        var gold = System.Windows.Application.Current.FindResource("TierS");

        var pair = Laid(panels, "ShopBadgeTemplate", new Hearthpulse.App.Overlay.ShopBadge(0, 1, "ELEMENTAL", false, false, "4.12") { Tip = "tip", Label = "Pair" });
        var dots = Of<System.Windows.Shapes.Ellipse>(pair).ToList();
        Assert.Equal(3, dots.Count);
        Assert.All(dots.Take(2), d => Assert.Same(text, d.Fill));
        Assert.Null(dots[2].Fill);
        var capsule = Of<System.Windows.Controls.Border>(pair).Single(b => b.Name == "Bd");
        Assert.True(Hearthpulse.App.Overlay.OverlayHit.GetInteractive(capsule));
        Assert.Equal("tip", capsule.ToolTip);
        Assert.Equal(24, capsule.ActualHeight, 3);
        Assert.InRange(capsule.ActualWidth, 40, 126);
        Assert.Contains(Of<System.Windows.Controls.TextBlock>(pair), t => t.Text == "4.12" && Shown(t));
        Assert.Contains(Of<Hearthpulse.App.Overlay.BgIcon>(pair), i => i.Tribe == "ELEMENTAL" && Shown(i));

        var triple = Laid(panels, "ShopBadgeTemplate", new Hearthpulse.App.Overlay.ShopBadge(0, 2, string.Empty, false, false, string.Empty));
        Assert.All(Of<System.Windows.Shapes.Ellipse>(triple), d => Assert.Same(gold, d.Fill));
        Assert.Same(gold, Of<System.Windows.Controls.Border>(triple).Single(b => b.Name == "Bd").BorderBrush);

        var ring = Laid(panels, "ShopGlowTemplate", new Hearthpulse.App.Overlay.ShopGlow(0, Triple: true, Strategy: true));
        var box = Of<System.Windows.Controls.Grid>(ring).First();
        Assert.False(box.IsHitTestVisible);
        Assert.Equal((WpfOverlay.TripleGlowWidth, WpfOverlay.TripleGlowHeight), (box.ActualWidth, box.ActualHeight));
        // A frame and corners, never an oval or a fill over the portrait (a gold oval read as Divine Shield).
        Assert.Empty(Of<System.Windows.Shapes.Ellipse>(ring));
        var paths = Of<System.Windows.Shapes.Path>(ring).ToList();
        Assert.All(paths, p => Assert.Null(p.Fill));
        Assert.Contains(paths, p => ReferenceEquals(p.Stroke, System.Windows.Application.Current.FindResource("TierTripleGlow")) && Shown(p));
        Assert.Contains(paths, p => ReferenceEquals(p.Stroke, gold) && Shown(p));
        Assert.Contains(paths, p => ReferenceEquals(p.Stroke, System.Windows.Application.Current.FindResource("Info")) && Shown(p));

        // Each mark alone: the other is hidden.
        var strategy = Laid(panels, "ShopGlowTemplate", new Hearthpulse.App.Overlay.ShopGlow(0, Triple: false, Strategy: true));
        Assert.DoesNotContain(Of<System.Windows.Shapes.Path>(strategy), p => ReferenceEquals(p.Stroke, gold) && Shown(p));
        var tripleOnly = Laid(panels, "ShopGlowTemplate", new Hearthpulse.App.Overlay.ShopGlow(0));
        Assert.DoesNotContain(Of<System.Windows.Shapes.Path>(tripleOnly), p => ReferenceEquals(p.Stroke, System.Windows.Application.Current.FindResource("Info")) && Shown(p));
    });

    /// <summary>A template of the overlay's panels laid out with <paramref name="item"/>.</summary>
    internal static System.Windows.FrameworkElement Laid(System.Windows.ResourceDictionary panels, string template, object item)
    {
        var host = new System.Windows.Controls.ContentControl
        {
            Resources = panels,
            Content = item,
            ContentTemplate = (System.Windows.DataTemplate)panels[template],
        };
        host.Measure(new System.Windows.Size(400, 300));
        host.Arrange(new System.Windows.Rect(0, 0, 400, 300));
        var frame = new System.Windows.Threading.DispatcherFrame();
        _ = System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        host.UpdateLayout();
        return host;
    }

    /// <summary>Laid out as shown (never put on screen, so IsVisible says nothing): nothing up the tree is collapsed.</summary>
    internal static bool Shown(System.Windows.DependencyObject element)
    {
        for (var e = element; e is not null; e = System.Windows.Media.VisualTreeHelper.GetParent(e))
        {
            if (e is System.Windows.UIElement { Visibility: not System.Windows.Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The elements of type <typeparamref name="T"/> under <paramref name="root"/>, in tree order.</summary>
    internal static IEnumerable<T> Of<T>(System.Windows.DependencyObject root) where T : System.Windows.DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is T found)
            {
                yield return found;
            }

            foreach (var nested in Of<T>(child))
            {
                yield return nested;
            }
        }
    }
}
