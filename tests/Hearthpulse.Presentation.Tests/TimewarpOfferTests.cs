using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The letters over the open Timewarped tavern (overlay redesign, design section 11, task AC11c and AC18) in both
/// compiled overlays: a medal over each option in the tavern row's own slots (138 apart, not the choice row's 340), the
/// letter and place for the player's board tribe, "all tribes" and a dimmed letter where the numbers say so, "not enough
/// data" below the thresholds; one line of the reason, and no medals, while the pool's numbers are not there; the
/// ordinary tavern marks and the choice row's "no data yet" badges hidden meanwhile.
/// </summary>
public sealed class TimewarpOfferTests
{
    private static BgDiscoverOption Option(int i) => new($"BG_TW_{i}", $"Timewarped {i}", 3, null);

    private static BgTimewarpCard Card(int slot, string? letter, double? place, bool rankable = true, bool allTribes = false) =>
        new($"BG_TW_{slot}", $"Timewarped {slot}", 3, slot, letter, place, place is null ? null : 0.3, place is null ? 0 : 120, rankable, allTribes);

    /// <summary>A recruit turn with the Timewarped tavern open on <paramref name="count"/> options, the pool's numbers in <paramref name="numbers"/>.</summary>
    private static LiveSnapshot Offer(int count, BgTimewarpView? numbers, string source = BgTimewarp.TavernSource) => LiveSnapshot.Empty with
    {
        InGame = true,
        HearthstoneRunning = true,
        Battlegrounds = new BattlegroundsView(8, 4, 6, "HERO_ME", 30, 0, 1, false, false, false, [], ["DEMON", "BEAST", "MURLOC", "QUILBOAR", "ELEMENTAL"], true,
            [], [], [], [], null, 0, [.. Enumerable.Range(0, 5).Select(i => new BgMinion($"BG_SHOP_{i}", $"Minion {i}", 2, 2, false, 2, []))], [])
        {
            DiscoverOptions = [.. Enumerable.Range(0, count).Select(Option)],
            DiscoverAdvice = [.. Enumerable.Range(0, count).Select(i => new ShopPick($"BG_TW_{i}", $"Timewarped {i}", 3, 50 - i, string.Empty, i == 1, i))],
            DiscoverSourceCardId = source,
            ShopAdvice = [new ShopPick("BG_SHOP_0", "Minion 0", 2, 50, "Triple", false, 0)],
            Timewarp = numbers,
        },
    };

    private static double SlotCentre(int slot, int count) => (WpfOverlay.ShopRowWidth / 2) + ((slot - ((count - 1) / 2.0)) * 138);

    [Theory]
    [InlineData(true, 4)]
    [InlineData(true, 5)]
    [InlineData(false, 4)]
    [InlineData(false, 5)]
    public void Medals_stand_on_the_tavern_slots_with_the_letter_for_the_board(bool wpf, int count)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var numbers = new BgTimewarpView(new BgTableTribe("ELEMENTAL", 4, 6),
            [.. new[] { Card(0, "S", 3.21), Card(1, "B", 4.4, allTribes: true), Card(2, "A", 3.9, rankable: false), Card(3, null, null), Card(4, "C", 4.7) }.Take(count)], [])
        {
            State = OwnStatsState.Ok,
        };

        model.Update(Offer(count, numbers), CardDb.Empty, new AppSettings(), null);

        var marks = ((IEnumerable<dynamic>)model.TimewarpMarks).ToList();
        Assert.Equal(count, marks.Count);
        Assert.Equal(Enumerable.Range(0, count).Select(i => SlotCentre(i, count)), marks.Select(m => (double)m.Left + (WpfOverlay.ShopMinionPitch / 2)));
        string Place(double value) => value.ToString("0.00", System.Globalization.CultureInfo.CurrentCulture);
        Assert.Equal(("S", Place(3.21), false, false), ((string)marks[0].Letter, (string)marks[0].Value, (bool)marks[0].AllTribes, (bool)marks[0].Rough));
        // No row for the board's tribe: the letter of every board, marked so.
        Assert.True((bool)marks[1].AllTribes);
        Assert.Contains("Across all boards", (string)marks[1].Tip, StringComparison.Ordinal);
        // The place may be off by more than 0.3: a dimmed letter, and the tooltip says how many games are behind it.
        Assert.True((bool)marks[2].Rough);
        Assert.Contains("120 games", (string)marks[2].Tip, StringComparison.Ordinal);
        // Below the thresholds: no letter, the words in its place.
        Assert.Equal((string.Empty, "few games"), ((string)marks[3].Letter, (string)marks[3].Value));
        Assert.Equal(string.Empty, (string)model.TimewarpState);

        // The ordinary tavern's marks and rings are hidden while it is open, and the choice row has no "no data yet" badges.
        Assert.True((bool)model.ShowShop);
        Assert.Empty((IEnumerable<dynamic>)model.ShopBadges);
        Assert.Empty((IEnumerable<dynamic>)model.ShopGlows);
        Assert.Empty((IEnumerable<dynamic>)model.DiscoverBadges);
        Assert.False((bool)model.ShowDiscover);

        // "Mark the best": the advisor's pick gets the ribbon; the choice row only names the source.
        model.Update(Offer(count, numbers), CardDb.Empty, new AppSettings { PickHints = PickHints.Highlight }, null);
        Assert.Equal(new[] { false, true }, ((IEnumerable<dynamic>)model.TimewarpMarks).Take(2).Select(m => (bool)m.Best));
        Assert.Contains("Timewarped Tavern", (string)model.DiscoverTitle, StringComparison.Ordinal);
        Assert.Empty((IEnumerable<dynamic>)model.DiscoverBadges);

        // Closed: the medals go, the ordinary marks come back.
        model.Update(Offer(0, numbers), CardDb.Empty, new AppSettings(), null);
        Assert.Empty((IEnumerable<dynamic>)model.TimewarpMarks);
        Assert.Single((IEnumerable<dynamic>)model.ShopGlows);
    }

    /// <summary>AC18: the pool's numbers are not there - one line of the reason in words, no medals and no dash for a number.</summary>
    [Theory]
    [InlineData(true, OwnStatsState.Offline, "Can't reach Hearthpulse: tiers aren't loaded")]
    [InlineData(false, OwnStatsState.Offline, "Can't reach Hearthpulse: tiers aren't loaded")]
    [InlineData(true, OwnStatsState.NotPublished, "No stats yet: tiers appear once enough games are played")]
    [InlineData(false, OwnStatsState.NotConfigured, "No Timewarped tiers: the stats pool isn't set up")]
    [InlineData(false, OwnStatsState.Rebuilding, "Tiers are being recounted: new ones come with the next count")]
    [InlineData(true, OwnStatsState.NoWindow, "No tiers for the current patch yet")]
    [InlineData(true, OwnStatsState.Unsupported, "Tiers aren't counted for this mode")]
    public void Without_the_numbers_one_line_says_why(bool wpf, OwnStatsState state, string line)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(Offer(4, new BgTimewarpView(null, [], []) { State = state }), CardDb.Empty, new AppSettings(), null);

        Assert.Equal(line, (string)model.TimewarpState);
        Assert.Empty((IEnumerable<dynamic>)model.TimewarpMarks);
        Assert.Empty((IEnumerable<dynamic>)model.ShopBadges);
        Assert.True((bool)model.ShowShop);

        // Another choice than the Timewarped tavern: no line, the usual badges.
        model.Update(Offer(3, new BgTimewarpView(null, [], []) { State = state }, source: "BG_HERO_POWER"), CardDb.Empty, new AppSettings(), null);
        Assert.Equal(string.Empty, (string)model.TimewarpState);
        Assert.Equal(3, ((IEnumerable<dynamic>)model.DiscoverBadges).Count());
    }

    /// <summary>The numbers have not come yet (or the game has none): "no data" over every option, still in its slot.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Before_the_numbers_every_option_says_no_data(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(Offer(5, null), CardDb.Empty, new AppSettings(), null);

        var marks = ((IEnumerable<dynamic>)model.TimewarpMarks).ToList();
        Assert.Equal(5, marks.Count);
        Assert.All(marks, m => Assert.Equal((string.Empty, "no data"), ((string)m.Letter, (string)m.Value)));
        Assert.Equal(SlotCentre(4, 5), (double)marks[4].Left + 69, 6);
    }

    /// <summary>The WPF medal template: the medium tier medal, interactive for its tooltip, dimmed when rough, with the all-tribes glyph.</summary>
    [Fact]
    public void Wpf_medal_template_has_the_medal_and_its_marks() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var panels = new System.Windows.ResourceDictionary { Source = new Uri("/Hearthpulse;component/Overlay/OverlayPanels.xaml", UriKind.Relative) };

        var rough = BgShopBadgesTests.Laid(panels, "TimewarpMarkTemplate", new Hearthpulse.App.Overlay.TimewarpMark(0, "A", "3.90", true, true, false) { Tip = "tip" });
        var mark = Assert.Single(BgShopBadgesTests.Of<Hearthpulse.App.Overlay.TierMark>(rough));
        Assert.Equal((Hearthpulse.App.Overlay.TierMarkSize.Medium, "A", "3.90"), (mark.Size, mark.Letter, mark.Value));
        Assert.Equal(0.6, mark.Opacity, 6);
        Assert.Equal("tip", mark.ToolTip);
        Assert.True(Hearthpulse.App.Overlay.OverlayHit.GetInteractive(mark));
        Assert.Contains(BgShopBadgesTests.Of<Hearthpulse.App.Overlay.BgIcon>(rough), i => i.Tribe == "ALL" && BgShopBadgesTests.Shown(i));

        // The longest notes stay inside a step of the tavern row (138), in both languages.
        foreach (var language in new[] { Loc.English, Loc.Russian })
        {
            Loc.Instance.SetLanguage(language);
            foreach (var note in new[] { Loc.T("Overlay.BgPicks.FewData"), Loc.T("Overlay.Badge.NoData") })
            {
                var noted = BgShopBadgesTests.Laid(panels, "TimewarpMarkTemplate", new Hearthpulse.App.Overlay.TimewarpMark(0, string.Empty, note, false, false, false));
                Assert.InRange(Assert.Single(BgShopBadgesTests.Of<Hearthpulse.App.Overlay.TierMark>(noted)).ActualWidth, 1, WpfOverlay.ShopMinionPitch);
            }
        }

        Loc.Instance.SetLanguage(Loc.English);
        var plain = BgShopBadgesTests.Laid(panels, "TimewarpMarkTemplate", new Hearthpulse.App.Overlay.TimewarpMark(0, "S", "3.21", false, false, false));
        Assert.Equal(1, Assert.Single(BgShopBadgesTests.Of<Hearthpulse.App.Overlay.TierMark>(plain)).Opacity, 6);
        Assert.DoesNotContain(BgShopBadgesTests.Of<Hearthpulse.App.Overlay.BgIcon>(plain), BgShopBadgesTests.Shown);
    });
}
