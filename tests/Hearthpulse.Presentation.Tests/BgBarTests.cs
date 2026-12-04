using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Battlegrounds bar ("bgbar") and the combat odds ("odds") in both hosts: the lobby's tribes and the season's tribes
/// it lacks as medallions, the rating of the mode, the "Pool" button, the bar waiting for the first tavern turn, and the
/// odds cells with damage ranges, unsimulated effects in the "≈" tooltip and a bottom line only while the damage cap cuts
/// the range (O-19, O-24).
/// </summary>
public sealed class BgBarTests : IDisposable
{
    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static BattlegroundsView View(IReadOnlyList<string> races, CombatOdds? odds = null, bool confirmed = true) =>
        new(11, 5, 6, "TB_BaconShop_HERO_72", 5, 2, 6, false, true, false, [], races, confirmed, [], [], [], [], null, 0, [], [])
        { CombatOdds = odds };

    private static dynamic Model(bool wpf, BattlegroundsView view, CardDb? cards = null, BattlegroundsRating? rating = null)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true, Rating = rating }, cards ?? CardDb.Empty,
            new AppSettings { ShowTurnTimer = false, ShowCombatOdds = true }, null);
        return model;
    }

    /// <summary>
    /// A season's pool: five minions of each of ten tribes, two Naga (a tribe the pool keeps two of is not in the
    /// rotation), one amalgam and one neutral minion.
    /// </summary>
    internal static CardDb SeasonCards()
    {
        string[] tribes = ["BEAST", "DEMON", "DRAGON", "ELEMENTAL", "MECHANICAL", "MURLOC", "PIRATE", "QUILBOAR", "UNDEAD", "ABERRATION"];
        var cards = new List<string>();
        var dbf = 1000;
        foreach (var tribe in tribes)
        {
            for (var i = 0; i < 5; i++)
            {
                cards.Add(Minion($"BG_{tribe}_{i}", $"{tribe} {i}", tribe, (i % 3) + 1, ++dbf));
            }
        }

        cards.Add(Minion("BG_NAGA_0", "Naga 0", "NAGA", 2, ++dbf));
        cards.Add(Minion("BG_NAGA_1", "Naga 1", "NAGA", 3, ++dbf));
        cards.Add(Minion("BG_AMALGAM", "Amalgam", "ALL", 1, ++dbf));
        cards.Add(Json(new { id = "BG_NEUTRAL", dbfId = ++dbf, name = "Neutral", type = "MINION", techLevel = 1, isBattlegroundsPoolMinion = true }));
        return CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("[" + string.Join(',', cards) + "]")));

        static string Minion(string id, string name, string tribe, int tier, int dbf) =>
            Json(new { id, dbfId = dbf, name, type = "MINION", races = new[] { tribe }, techLevel = tier, attack = tier + 1, health = tier + 2, isBattlegroundsPoolMinion = true });

        static string Json(object card) => System.Text.Json.JsonSerializer.Serialize(card);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_bar_shows_the_lobby_tribes_and_the_season_tribes_the_lobby_lacks(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(["MURLOC", "BEAST", "DEMON", "DRAGON", "ELEMENTAL"]), SeasonCards());

        var present = ((IEnumerable<dynamic>)model.BarTribes).ToList();
        Assert.Equal(["MURLOC", "BEAST", "DEMON", "DRAGON", "ELEMENTAL"], present.Select(t => (string)t.Key));
        Assert.All(present, t => Assert.False((bool)t.Missing || (bool)t.Guessed));
        // The season is the ten tribes with five pool minions or more: Naga (two) is not in it, so never "missing".
        var missing = ((IEnumerable<dynamic>)model.MissingTribes).ToList();
        Assert.Equal(["ABERRATION", "MECHANICAL", "PIRATE", "QUILBOAR", "UNDEAD"], missing.Select(t => (string)t.Key));
        Assert.All(missing, t => Assert.True((bool)t.Missing));
        Assert.Equal("Not in this lobby: Aberrations, Mechs, Pirates, Quilboar, Undead", (string)model.MissingTribesTip);
        Assert.StartsWith("In this lobby: Murlocs, Beasts, Demons, Dragons, Elementals.", (string)model.BarTribesTip, StringComparison.Ordinal);

        Loc.Instance.SetLanguage(Loc.Russian);
        model = Model(wpf, View(["MURLOC", "BEAST", "DEMON", "DRAGON", "ELEMENTAL"]), SeasonCards());
        Assert.StartsWith("Нет в этом лобби: ", (string)model.MissingTribesTip, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_lobby_seen_only_in_the_tavern_or_still_read_rules_no_tribe_out(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var guessed = Model(wpf, View(["MURLOC", "BEAST"], confirmed: false), SeasonCards());
        Assert.All((IEnumerable<dynamic>)guessed.BarTribes, t => Assert.True((bool)t.Guessed));
        Assert.Empty((IEnumerable<dynamic>)guessed.MissingTribes);
        Assert.Equal(string.Empty, (string)guessed.MissingTribesTip);
        Assert.StartsWith("Tribes seen in the tavern, not confirmed yet: Murlocs, Beasts", (string)guessed.BarTribesTip, StringComparison.Ordinal);

        var reading = Model(wpf, View([]), SeasonCards());
        Assert.Empty((IEnumerable<dynamic>)reading.BarTribes);
        Assert.Empty((IEnumerable<dynamic>)reading.MissingTribes);
        Assert.Equal("Reading the lobby…", (string)reading.LobbyWaitText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_bar_rating_is_the_modes_own_and_a_dash_without_one(bool wpf)
    {
        Assert.Equal(6751.ToString("N0", CultureInfo.CurrentCulture), (string)Model(wpf, View(["BEAST"]), rating: new BattlegroundsRating(6751, 5200)).Rating);
        Assert.Equal(5200.ToString("N0", CultureInfo.CurrentCulture),
            (string)Model(wpf, View(["BEAST"]) with { IsDuos = true }, rating: new BattlegroundsRating(6751, 5200)).Rating);
        Assert.Equal("—", (string)Model(wpf, View(["BEAST"])).Rating);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_pool_button_opens_the_minion_pool_whose_tribe_chips_filter_it(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(["BEAST", "DRAGON"]));
        // The open hub's "Tiers" tab is on the player's tavern tier (5), so the button is lit; it folds the hub, and opens it
        // again on that tier.
        Assert.True((bool)model.PoolOpen);
        model.TogglePool.Execute(null);
        Assert.False((bool)model.PoolOpen);
        model.TogglePool.Execute(null);
        Assert.True((bool)model.ShowBgHub && (bool)model.PoolOpen);
        Assert.Equal(5, (int)model.SelectedTier);
        Assert.Equal("Tier 5", (string)model.BrowserTitle);
        Assert.Equal([string.Empty, "BEAST", "DRAGON"], ((IEnumerable<dynamic>)model.TribeChips).Select(c => (string)c.Key));
        Assert.Equal("All tribes", (string)((IEnumerable<dynamic>)model.TribeChips).First().Name);
        Assert.True((bool)((IEnumerable<dynamic>)model.TribeChips).First().Selected);

        model.SelectTribe.Execute("DRAGON");
        Assert.Equal("Dragons", (string)model.BrowserScope);
        Assert.Equal(5, (int)model.SelectedTier);
        Assert.Equal(["DRAGON"], ((IEnumerable<dynamic>)model.TribeChips).Where(c => (bool)c.Selected).Select(c => (string)c.Key));
        // "All tribes" lifts the filter; so does the same chip again.
        model.SelectTribe.Execute(string.Empty);
        Assert.Equal("minions in this lobby", (string)model.BrowserScope);
        model.SelectTribe.Execute("BEAST");
        model.SelectTribe.Execute("BEAST");
        Assert.Equal([string.Empty], ((IEnumerable<dynamic>)model.TribeChips).Where(c => (bool)c.Selected).Select(c => (string)c.Key));

        // The button again closes the pool; it opens again at the tier shown last.
        model.SelectTier.Execute(3);
        model.TogglePool.Execute(null);
        Assert.False((bool)model.PoolOpen);
        model.TogglePool.Execute(null);
        Assert.Equal(3, (int)model.SelectedTier);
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
