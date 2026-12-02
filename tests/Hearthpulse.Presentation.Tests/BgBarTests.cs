using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Battlegrounds bar ("bgbar") and the combat odds ("odds") in both hosts: the lobby's tribes as a line of text,
/// the tribe filter in the tier list, the bar waiting for the first tavern turn, and the odds cells with damage ranges,
/// unsimulated effects in the "≈" tooltip and a bottom line only while the damage cap cuts the range (O-19, O-24).
/// </summary>
public sealed class BgBarTests : IDisposable
{
    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static BattlegroundsView View(IReadOnlyList<string> races, CombatOdds? odds = null) =>
        new(11, 5, 6, "TB_BaconShop_HERO_72", 5, 2, 6, false, true, false, [], races, true, [], [], [], [], null, 0, [], [])
        { CombatOdds = odds };

    private static dynamic Model(bool wpf, BattlegroundsView view)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true }, CardDb.Empty,
            new AppSettings { ShowTurnTimer = false, ShowCombatOdds = true }, null);
        return model;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_bar_lists_the_lobby_tribes_as_text_and_says_when_they_are_still_read(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        Assert.Equal("Tribes: Beast, Dragon", (string)Model(wpf, View(["BEAST", "DRAGON"])).TribesLine);
        Assert.Equal("Tribes: reading the lobby…", (string)Model(wpf, View([])).TribesLine);
        // The view styles the label apart from the values: split where the key puts its value.
        var known = Model(wpf, View(["BEAST", "DRAGON"]));
        Assert.Equal(("Tribes:", "Beast, Dragon"), ((string)known.TribesLabel, (string)known.TribesNames));
        var reading = Model(wpf, View([]));
        Assert.Equal(("Tribes:", "reading the lobby…"), ((string)reading.TribesLabel, (string)reading.TribesNames));

        Loc.Instance.SetLanguage(Loc.Russian);
        Assert.StartsWith("Расы: ", (string)Model(wpf, View(["BEAST", "DRAGON"])).TribesLine, StringComparison.Ordinal);
        Assert.Equal("Расы: лобби считывается…", (string)Model(wpf, View([])).TribesLine);
        Assert.Equal(("Расы:", "лобби считывается…"), ((string)Model(wpf, View([])).TribesLabel, (string)Model(wpf, View([])).TribesNames));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_tier_button_opens_the_list_whose_tribe_chips_filter_it(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(["BEAST", "DRAGON"]));

        model.SelectTier.Execute(3);
        Assert.Equal(3, (int)model.SelectedTier);
        Assert.Equal("Tier 3", (string)model.BrowserTitle);
        Assert.Equal(new[] { "BEAST", "DRAGON" }, ((IEnumerable<dynamic>)model.TribeChips).Select(c => (string)c.Key));

        model.SelectTribe.Execute("DRAGON");
        Assert.Equal("Dragon", (string)model.BrowserScope);
        Assert.Equal(3, (int)model.SelectedTier);
        // The same chip again lifts the filter.
        model.SelectTribe.Execute("DRAGON");
        Assert.DoesNotContain((IEnumerable<dynamic>)model.TribeChips, c => (bool)c.Selected);
        Assert.Equal("minions in this lobby", (string)model.BrowserScope);
    }

    /// <param name="dealt">The top of the damage you deal (8 fights in 10), from 8.</param>
    /// <param name="taken">The top of the damage you take, from 9.</param>
    private static CombatOdds Odds(int unsimulated = 1, double lethal = 0.311, double kill = 0.197, int cap = 0, int dealt = 16, int taken = 17) =>
        new(0.355, 0.324, 0.321, unsimulated)
        {
            Runs = 4000,
            DamageDealt = new DamageSpread(12, 8, dealt, Math.Max(dealt, 20), [1]),
            DamageTaken = new DamageSpread(13, 9, taken, Math.Max(taken, 21), [1]),
            LethalTaken = lethal,
            LethalDealt = kill,
            DamageCap = cap,
        };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Odds_show_damage_ranges_both_ways_and_unsimulated_effects_in_the_mark_tooltip(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = Model(wpf, View(["BEAST"], Odds()));

        Assert.Equal("Нанесёте 8–16", (string)model.OddsDamageWin);
        Assert.Equal("Получите 9–17", (string)model.OddsDamageLoss);
        // The bottom row: the damage under each share, the tie share between them.
        Assert.Equal(("Нанесёте 8–16", "Получите 9–17"), ((string)model.OddsWinLine, (string)model.OddsLossLine));
        Assert.Equal("Ничья " + Hearthpulse.App.Overlay.OverlayFormat.Percent(0.324), (string)model.OddsTieShare);
        // The "≈" mark says the odds are not exact; its tooltip says why (O-24).
        Assert.Equal(string.Empty, (string)model.OddsNote);
        Assert.True((bool)model.OddsEstimated);
        Assert.Equal("1 эффект не учтён", (string)model.OddsEstimatedTip);
        // The skull chips carry the share only; their names and tooltips say whose death it is.
        Assert.Equal(Hearthpulse.App.Overlay.OverlayFormat.Percent(0.311), (string)model.OddsLethal);
        Assert.Equal(Hearthpulse.App.Overlay.OverlayFormat.Percent(0.197), (string)model.OddsKill);
        Assert.True((bool)model.LethalDanger);

        Loc.Instance.SetLanguage(Loc.English);
        model = Model(wpf, View(["BEAST"], Odds()));
        Assert.Equal(("You deal 8–16", "You take 9–17"), ((string)model.OddsDamageWin, (string)model.OddsDamageLoss));
        Assert.Equal("Tie " + Hearthpulse.App.Overlay.OverlayFormat.Percent(0.324), (string)model.OddsTieShare);
        Assert.Equal("1 effect not simulated", (string)model.OddsEstimatedTip);

        // No damage range (that result never came up): the result's name, so colour is never the only sign.
        model = Model(wpf, View(["BEAST"], Odds() with { DamageDealt = null, DamageTaken = null }));
        Assert.Equal(("Win", "Loss"), ((string)model.OddsWinLine, (string)model.OddsLossLine));
        Loc.Instance.SetLanguage(Loc.Russian);
        model = Model(wpf, View(["BEAST"], Odds() with { DamageDealt = null, DamageTaken = null }));
        Assert.Equal(("Победа", "Поражение"), ((string)model.OddsWinLine, (string)model.OddsLossLine));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Odds_drop_empty_lethal_cells_and_show_the_cap_only_where_the_damage_reaches_it(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(["BEAST"], Odds(unsimulated: 0, lethal: 0, kill: 0)));
        Assert.Equal(string.Empty, (string)model.OddsLethal);
        Assert.Equal(string.Empty, (string)model.OddsKill);
        Assert.Equal(string.Empty, (string)model.OddsNote);
        Assert.False((bool)model.LethalDanger);
        Assert.False((bool)model.OddsEstimated);

        // The game cuts the damage at the cap, so a range it cuts ends on it: 9-17 under a cap of 17 says so, and so does
        // a range only the damage you deal reaches (8-16 under 16, the damage you take 9-12). A cap neither reaches says
        // nothing (Q1 of the release cleanup QA).
        // The note is the tooltip of the cap's glyph, shown by each range the cap cuts.
        (string Note, bool Dealt, bool Taken) Cap(CombatOdds odds)
        {
            var capped = Model(wpf, View(["BEAST"], odds));
            return ((string)capped.OddsNote, (bool)capped.OddsDealtCapped, (bool)capped.OddsTakenCapped);
        }

        Assert.Equal(("Hero damage capped at 17", false, true), Cap(Odds(unsimulated: 0, cap: 17)));
        Assert.Equal(("Hero damage capped at 16", true, false), Cap(Odds(unsimulated: 0, cap: 16, taken: 12)));
        Assert.Equal(("Hero damage capped at 16", true, true), Cap(Odds(unsimulated: 0, cap: 16)));
        Assert.Equal((string.Empty, false, false), Cap(Odds(unsimulated: 0, cap: 18)));
        var both = Model(wpf, View(["BEAST"], Odds(unsimulated: 2, cap: 17)));
        Assert.Equal("Hero damage capped at 17", (string)both.OddsNote);
        Assert.Equal("2 effects not simulated", (string)both.OddsEstimatedTip);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_bar_waits_for_the_first_tavern_turn(bool wpf)
    {
        // The hero pick: no turn, no tavern, the lobby still read - the bar is not shown (O-19).
        var pick = View(["BEAST"]) with { IsHeroSelection = true, HeroCardId = null, Turn = 0 };
        Assert.False((bool)Model(wpf, pick).ShowBattlegrounds);
        Assert.True((bool)Model(wpf, View(["BEAST"])).ShowBattlegrounds);
    }
}
