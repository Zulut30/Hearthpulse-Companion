using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Timewarped cards ("bg-timewarp-pool", AC9, AC18; P3 of TASK-2026-12-03) in both hosts, on a made-up
/// <see cref="BgTimewarpView"/>: the sections (the board's cards first; ranked letters by place, a wide interval and too
/// few games under "Not enough data"; by tribe without the pool's numbers, a mixed board's main tribe first), which of
/// them are open, the card's own names, the marks (all boards, dimmed, in the tavern now, ±h places), the board's tribe,
/// the tier of the latest offer, the note for each state of the pool's answer, the tab folded by screen or by the
/// player's kept choice, and no panel in a game without the Timewarped tavern.
/// </summary>
public sealed class BgTimewarpPanelTests : IDisposable
{
    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new[]
    {
        new { id = "TW_MUSICIAN", dbfId = 1, name = "Timewarped Musician", type = "MINION", races = new[] { "PIRATE" } },
        new { id = "TW_SUNBATHER", dbfId = 2, name = "Timewarped Sunbather", type = "MINION", races = new[] { "QUILBOAR" } },
        new { id = "TW_CYCLONE", dbfId = 3, name = "Timewarped Cyclone", type = "MINION", races = new[] { "ELEMENTAL" } },
        new { id = "TW_CAT", dbfId = 4, name = "Timewarped Stray Cat", type = "MINION", races = new[] { "BEAST" } },
        new { id = "TW_GIANT", dbfId = 5, name = "Timewarped Giant", type = "MINION", races = new[] { "ALL" } },
    }))));

    private static BgTimewarpCard Card(string id, string name, int tier, string? letter, double? place, bool rankable = true, bool all = false, int slot = -1) =>
        new(id, name, tier, slot, letter, place, letter is null ? null : 0.3, letter is null ? 4 : 120, rankable, all)
        {
            HalfWidth = letter is null ? null : rankable ? 0.2 : 0.42,
        };

    private static BgTimewarpView Timewarp(OwnStatsState state = OwnStatsState.Ok, BgTableTribe? table = null, bool offer = true) =>
        new(table ?? new BgTableTribe("ELEMENTAL", 4, 6),
            offer ? [Card("TW_CYCLONE", "Timewarped Cyclone", 3, "B", 4.21, all: true, slot: 0), Card("TW_GIANT", "Timewarped Giant", 5, "S", 3.1, slot: 1)] : [],
            [
                Card("TW_GIANT", "Timewarped Giant", 5, "S", 3.1),
                Card("TW_SUNBATHER", "Timewarped Sunbather", 3, "A", 3.95, rankable: false),
                Card("TW_CYCLONE", "Timewarped Cyclone", 3, "B", 4.21, all: true),
                Card("TW_CAT", "Timewarped Stray Cat", 3, null, null),
                Card("TW_MUSICIAN", "Timewarped Musician", 3, "S", 3.62),
            ])
        { State = state };

    private static BattlegroundsView View(BgTimewarpView? timewarp, bool heroPick = false) =>
        new(9, 4, 6, heroPick ? null : "TB_BaconShop_HERO_72", 20, 0, 3, false, false, heroPick, [], ["BEAST"], true, [], [], [], [], null, 0, [], [])
        { Timewarp = timewarp };

    private static void Show(dynamic model, BattlegroundsView view, bool on = true, AppSettings? settings = null) =>
        model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true }, Cards, settings ?? new AppSettings { ShowTimewarpPool = on }, null);

    private static dynamic Model(bool wpf, BattlegroundsView view)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        Show(model, view);
        return model;
    }

    private static List<dynamic> Groups(object model) => ((IEnumerable<dynamic>)((dynamic)model).TimewarpGroups).ToList();

    private static List<dynamic> Rows(object model, string key) =>
        ((IEnumerable<dynamic>)Groups(model).Single(g => (string)g.Key == key).Rows).ToList();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Cards_for_the_board_lead_then_the_rest_by_place_with_their_marks(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(Timewarp()));

        Assert.True((bool)model.ShowTimewarpPool);
        Assert.Equal(("Your board: Elementals", "ELEMENTAL"), ((string)model.TimewarpBoard, (string)model.TimewarpBoardTribe));
        Assert.Equal((string.Empty, string.Empty), ((string)model.TimewarpState, (string)model.TimewarpHint));
        Assert.Equal("Hearthpulse stats pool", (string)model.TimewarpSource);
        // Tiers 3 and 5; the open offer has most of its cards on 3.
        var tiers = ((IEnumerable<dynamic>)model.TimewarpTiers).ToList();
        Assert.Equal([3, 5], tiers.Select(t => (int)t.Tier));
        Assert.Equal([true, false], tiers.Select(t => (bool)t.IsSelected));

        // For the Elemental board first and open; the other ranked cards and "Not enough data" folded to their headers.
        var groups = Groups((object)model);
        Assert.Equal(["fit", "rest", "few"], groups.Select(g => (string)g.Key));
        Assert.Equal(["For your board", "Other cards", "Not enough data"], groups.Select(g => (string)g.Title));
        Assert.Equal([true, false, false], groups.Select(g => (bool)g.Expanded));
        Assert.Equal(["ELEMENTAL", string.Empty, string.Empty], groups.Select(g => (string)g.Tribe));
        Assert.Equal(["For your board: 1 card", "Other cards: 1 card", "Not enough data: 2 cards"], groups.Select(g => (string)g.Name));

        // The card's own name, its medal, place and first tribe.
        var fit = Rows((object)model, "fit");
        Assert.Equal(["Timewarped Cyclone"], fit.Select(r => (string)r.Name));
        Assert.Equal(("B", 4.21.ToString("0.00"), "ELEMENTAL"), ((string)fit[0].Letter, (string)fit[0].Place, (string)fit[0].Tribe));
        // Every board's numbers, the player's tribe having none: marked. In the tavern now: the bar, and the first line of
        // the enlarged card's caption, with "N games, ±h places".
        Assert.Equal(("all boards", true), ((string)fit[0].Mark, (bool)fit[0].InShop));
        Assert.StartsWith("In the tavern now\nB · average place " + 4.21.ToString("0.00") + " · 120 games, ±" + 0.2.ToString("0.00") + " places",
            (string)fit[0].Caption, StringComparison.Ordinal);
        var rest = Rows((object)model, "rest");
        Assert.Equal(("Timewarped Musician", "S", "PIRATE", string.Empty, false), ((string)rest[0].Name, (string)rest[0].Letter, (string)rest[0].Tribe, (string)rest[0].Mark, (bool)rest[0].InShop));

        // Under "Not enough data": the A too wide to rank by (dimmed, its place and ±h kept), then the card without a letter.
        var few = Rows((object)model, "few");
        Assert.Equal(["Timewarped Sunbather", "Timewarped Stray Cat"], few.Select(r => (string)r.Name));
        Assert.Equal(("A", 3.95.ToString("0.00"), true), ((string)few[0].Letter, (string)few[0].Place, (bool)few[0].Rough));
        Assert.Equal("A · average place " + 3.95.ToString("0.00") + " · 120 games, ±" + 0.42.ToString("0.00") + " places\nFew games: the place may still move",
            (string)few[0].Caption);
        Assert.Equal((string.Empty, "–", "Not enough data", false), ((string)few[1].Letter, (string)few[1].Place, (string)few[1].Medal, (bool)few[1].Rough));
        Assert.All(few, r => Assert.True((bool)r.Graded));
        Assert.Equal("Not enough data: 4 games", (string)few[1].Caption);

        // Tier 5: the card of every tribe fits any board.
        model.SelectTimewarpTier.Execute(5);
        Assert.Equal(["fit"], Groups((object)model).Select(g => (string)g.Key));
        Assert.Equal(["ALL"], Rows((object)model, "fit").Select(r => (string)r.Tribe));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_section_folds_and_opens_and_stays_so_until_the_next_game(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(Timewarp()));
        model.ToggleTimewarpGroup.Execute("few");
        model.ToggleTimewarpGroup.Execute("fit");
        Assert.Equal([false, false, true], Groups((object)model).Select(g => (bool)g.Expanded));
        Assert.Equal(["\U000F0142", "\U000F0142", "\U000F0140"], Groups((object)model).Select(g => (string)g.Glyph));

        // Kept across tiers and updates.
        model.SelectTimewarpTier.Execute(5);
        model.SelectTimewarpTier.Execute(3);
        Show(model, View(Timewarp()));
        Assert.Equal([false, false, true], Groups((object)model).Select(g => (bool)g.Expanded));

        // A new game: the first section open again.
        model.Update(LiveSnapshot.Empty with { InGame = true }, Cards, new AppSettings(), null);
        Show(model, View(Timewarp()));
        Assert.Equal([true, false, false], Groups((object)model).Select(g => (bool)g.Expanded));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_list_is_rebuilt_only_when_its_inputs_change(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var timewarp = Timewarp();
        var model = Model(wpf, View(timewarp));
        var groups = model.TimewarpGroups;
        Show(model, View(timewarp));
        Assert.Same(groups, model.TimewarpGroups);

        // The tracker hands a new pool list when the board's tribe changes (here the mixed boards have numbers of their
        // own): rebuilt, one ranked list for a mixed board.
        Show(model, View(timewarp with { Table = new BgTableTribe("BEAST", 2, 5), Pool = [.. timewarp.Pool.Select(c => c with { AllTribes = false })] }));
        Assert.NotSame(groups, model.TimewarpGroups);
        Assert.Equal(["rest", "few"], Groups((object)model).Select(g => (string)g.Key));
        Assert.Equal("All cards", (string)Groups((object)model)[0].Title);
        Assert.Equal(["Timewarped Musician", "Timewarped Cyclone"], Rows((object)model, "rest").Select(r => (string)r.Name));
        Assert.All(Rows((object)model, "rest"), r => Assert.Equal(string.Empty, (string)r.Mark));
        Assert.Equal("Your board: mixed", (string)model.TimewarpBoard);
        Assert.Equal("MIXED", (string)model.TimewarpBoardTribe);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_empty_board_takes_every_boards_numbers_and_says_so_once(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(Timewarp() with { Table = null }));
        Assert.Equal(("Empty board — tiers for all boards", string.Empty), ((string)model.TimewarpBoard, (string)model.TimewarpBoardTribe));
        Assert.Equal(["rest", "few"], Groups((object)model).Select(g => (string)g.Key));
        Assert.All(Rows((object)model, "rest"), r => Assert.Equal(string.Empty, (string)r.Mark));
    }

    [Theory]
    [InlineData(true, OwnStatsState.Loading, "Loading tiers…")]
    [InlineData(false, OwnStatsState.Loading, "Loading tiers…")]
    [InlineData(true, OwnStatsState.Offline, "Can't reach Hearthpulse: tiers aren't loaded.")]
    [InlineData(false, OwnStatsState.Offline, "Can't reach Hearthpulse: tiers aren't loaded.")]
    [InlineData(true, OwnStatsState.NotPublished, "No stats yet: tiers appear once enough games are played.")]
    [InlineData(false, OwnStatsState.NotPublished, "No stats yet: tiers appear once enough games are played.")]
    [InlineData(true, OwnStatsState.NotConfigured, "The Hearthpulse stats pool isn't set up: no tiers.")]
    [InlineData(false, OwnStatsState.Rebuilding, "The stats are being recounted: tiers will be back soon.")]
    [InlineData(true, OwnStatsState.NoWindow, "No stats for this patch yet: tiers appear once enough games are played.")]
    [InlineData(false, OwnStatsState.Unsupported, "Tiers aren't counted for this mode yet.")]
    public void Without_the_pools_numbers_a_note_says_why_and_the_cards_go_by_tribe(bool wpf, OwnStatsState state, string line)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(Timewarp(state)));

        Assert.True((bool)model.ShowTimewarpPool);
        Assert.Equal(line, (string)model.TimewarpState);
        Assert.Equal("Cards by tribe, the ones for your board first.", (string)model.TimewarpHint);
        Assert.Equal(string.Empty, (string)model.TimewarpSource);
        // The board's cards, then one section a tribe by name, only the first open; the rows carry no tribe glyph of their own.
        var groups = Groups((object)model);
        Assert.Equal(["fit", "tribe:BEAST", "tribe:PIRATE", "tribe:QUILBOAR"], groups.Select(g => (string)g.Key));
        Assert.Equal([true, false, false, false], groups.Select(g => (bool)g.Expanded));
        Assert.Equal(["Timewarped Cyclone"], Rows((object)model, "fit").Select(r => (string)r.Name));
        var rows = groups.SelectMany(g => (IEnumerable<dynamic>)g.Rows).ToList();
        // No medal, no place, no dash in place of a number of its own.
        Assert.All(rows, r => Assert.False((bool)r.Graded));
        Assert.All(rows, r => Assert.Equal(string.Empty, (string)r.Place));
        Assert.All(rows, r => Assert.Equal(string.Empty, (string)r.Tribe));
    }

    /// <summary>
    /// A mixed board has no section of its own: its most common tribe leads the tribes and is open; the card of every
    /// tribe and the cards without one come last.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_mixed_board_leads_with_its_most_common_tribe(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var timewarp = Timewarp(OwnStatsState.Offline);
        var model = Model(wpf, View(timewarp with
        {
            Table = new BgTableTribe("QUILBOAR", 2, 5),
            Pool = [.. timewarp.Pool, Card("TW_GIANT", "Timewarped Giant", 3, null, null), Card("TW_NONE", "Timewarped Nobody", 3, null, null)],
        }));

        var groups = Groups((object)model);
        Assert.Equal(["tribe:QUILBOAR", "tribe:BEAST", "tribe:ELEMENTAL", "tribe:PIRATE", "tribe:ALL", "tribe:"], groups.Select(g => (string)g.Key));
        Assert.Equal(["Quilboar", "Beasts", "Elementals", "Pirates", "All tribes", "Neutral"], groups.Select(g => (string)g.Title));
        Assert.Equal([true, false, false, false, false, false], groups.Select(g => (bool)g.Expanded));
    }

    /// <summary>Every state but Ok has words of its own (Overlay.Timewarp.State.*, for the tavern's letters too), the same in both hosts.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ru")]
    public void Each_state_of_the_pools_answer_has_its_own_line(string language)
    {
        Loc.Instance.SetLanguage(language);
        var states = Enum.GetValues<OwnStatsState>().Where(s => s != OwnStatsState.Ok).ToList();
        var lines = states.Select(AvaOverlay.TimewarpStateText).ToList();
        Assert.All(lines, l => Assert.False(string.IsNullOrWhiteSpace(l)));
        Assert.Equal(lines.Count, lines.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(lines, states.Select(WpfOverlay.TimewarpStateText));
        Assert.Equal(string.Empty, WpfOverlay.TimewarpStateText(OwnStatsState.Ok));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void No_panel_without_the_Timewarped_tavern_at_the_hero_pick_or_with_its_setting_off(bool wpf)
    {
        Assert.False((bool)Model(wpf, View(null)).ShowTimewarpPool);
        Assert.False((bool)Model(wpf, View(Timewarp(), heroPick: true)).ShowTimewarpPool);
        Assert.False((bool)Model(wpf, View(Timewarp() with { Pool = [] })).ShowTimewarpPool);
        dynamic off = wpf ? new WpfOverlay() : new AvaOverlay();
        Show(off, View(Timewarp()), on: false);
        Assert.False((bool)off.ShowTimewarpPool);
        Assert.True(new AppSettings().ShowTimewarpPool);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_chevron_folds_the_list_and_the_russian_names_stay_whole(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var russian = new BgTimewarpView(new BgTableTribe("ELEMENTAL", 4, 6), [],
            [Card("TW_MUSICIAN", "Хрономальный музыкант", 3, "S", 3.6), Card("TW_CAT", "Хрономальная бродячая кошка", 3, "A", 3.9)])
        { State = OwnStatsState.Ok };
        var model = Model(wpf, View(russian));
        Assert.Equal(["Хрономальный музыкант", "Хрономальная бродячая кошка"], Rows((object)model, "rest").Select(r => (string)r.Name));
        Assert.Equal(("Все карты", "Все карты: 2 карты"), ((string)Groups((object)model)[0].Title, (string)Groups((object)model)[0].Name));
        Assert.Equal("Ваш стол: Элементали", (string)model.TimewarpBoard);
        Assert.Equal(["Хрономальные, уровень 3"], ((IEnumerable<dynamic>)model.TimewarpTiers).Select(t => (string)t.Name));

        Assert.False((bool)model.TimewarpCollapsed);
        Assert.Equal(("\U000F0141", "Свернуть хрономальные карты к краю"), ((string)model.TimewarpToggleGlyph, (string)model.TimewarpToggleTip));
        model.ToggleTimewarp.Execute(null);
        Assert.True((bool)model.TimewarpCollapsed);
        Assert.Equal(("\U000F0142", "Показать хрономальные карты"), ((string)model.TimewarpToggleGlyph, (string)model.TimewarpToggleTip));

        // The chevron's name follows a language change with the next update (fresh settings: open again).
        Loc.Instance.SetLanguage(Loc.English);
        Show(model, View(russian));
        Assert.Equal("Fold Timewarped cards to the edge", (string)model.TimewarpToggleTip);
    }

    /// <summary>
    /// Folded by default where the open list would lie on the leaderboard (16:10, 4:3, 16:9 at overlay scale 1.4), open on
    /// 16:9 at scale 1 and on wider screens; the player's choice is kept in the settings, which the host saves, and wins
    /// on any screen after that.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_panel_folds_by_screen_until_the_player_chooses_and_keeps_the_choice(bool wpf)
    {
        var settings = new AppSettings();
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var saved = 0;
        if (wpf)
        {
            ((WpfOverlay)model).TimewarpFoldChanged += () => saved++;
        }
        else
        {
            ((AvaOverlay)model).TimewarpFoldChanged += () => saved++;
        }

        foreach (var (width, height, folded) in new[] { (1920.0, 1080.0, false), (2520.0, 1080.0, false), (1728.0, 1080.0, true), (1440.0, 1080.0, true), (1920 / 1.4, 1080 / 1.4, true) })
        {
            model.ArrangeLeaderboard(width, height, settings);
            Show(model, View(Timewarp()), settings: settings);
            Assert.True((bool)model.TimewarpCollapsed == folded, $"{width} x {height}");
        }

        model.ToggleTimewarp.Execute(null);
        Assert.False((bool)model.TimewarpCollapsed);
        Assert.Equal((false, 1), (settings.TimewarpCollapsed, saved));

        // Kept: the next run reads it from the saved settings, on any screen.
        dynamic next = wpf ? new WpfOverlay() : new AvaOverlay();
        var reread = AppSettings.FromJson(settings.ToJson());
        next.ArrangeLeaderboard(1440.0, 1080.0, reread);
        Show(next, View(Timewarp()), settings: reread);
        Assert.False((bool)next.TimewarpCollapsed);
    }

    /// <summary>
    /// Both panels can be open at once: the Timewarped tier tabs are named apart from the minion pool's (agent-ready). A
    /// card of the tavern without a tribe never fits the board.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_tier_tabs_are_named_apart_from_the_pools(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var timewarp = Timewarp();
        var model = Model(wpf, View(timewarp with { Pool = [.. timewarp.Pool, Card("BG37_HeroPowerSpell_000", "Power of the Tavern", 3, "C", 4.6)] }));
        model.SelectTier.Execute(3);

        var pool = ((IEnumerable<dynamic>)model.Tiers).Select(t => (string)t.Name).ToList();
        var timewarped = ((IEnumerable<dynamic>)model.TimewarpTiers).Select(t => (string)t.Name).ToList();
        Assert.Equal(["Timewarped, tier 3", "Timewarped, tier 5"], timewarped);
        Assert.NotEmpty(pool);
        Assert.Empty(pool.Intersect(timewarped));

        Assert.Equal(["Timewarped Musician", "Power of the Tavern"], Rows((object)model, "rest").Select(r => (string)r.Name));
    }
}
