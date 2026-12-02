using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Timewarped cards ("bg-timewarp-pool", AC9, AC18) in both hosts, on a made-up <see cref="BgTimewarpView"/>: the
/// order (letters by place, a wide interval after them, "Not enough data" last), the marks (all boards, dimmed, in the
/// tavern now), the board's tribe, the tier of the latest offer, the line for each state of the pool's answer, and no
/// panel in a game without the Timewarped tavern.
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
        new(id, name, tier, slot, letter, place, letter is null ? null : 0.3, letter is null ? 4 : 120, rankable, all);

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

    private static void Show(dynamic model, BattlegroundsView view, bool on = true) =>
        model.Update(LiveSnapshot.Empty with { Battlegrounds = view, InGame = true }, Cards, new AppSettings { ShowTimewarpPool = on }, null);

    private static dynamic Model(bool wpf, BattlegroundsView view)
    {
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        Show(model, view);
        return model;
    }

    private static List<dynamic> Rows(object model, string list) => ((IEnumerable<dynamic>)(list == "few" ? ((dynamic)model).TimewarpFewRows : ((dynamic)model).TimewarpRows)).ToList();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Cards_of_the_offers_tier_go_by_place_with_their_marks(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(Timewarp()));

        Assert.True((bool)model.ShowTimewarpPool);
        Assert.Equal(("Your board: Elementals", "ELEMENTAL"), ((string)model.TimewarpBoard, (string)model.TimewarpBoardTribe));
        Assert.Equal(string.Empty, (string)model.TimewarpState);
        Assert.Equal("Hearthpulse stats pool", (string)model.TimewarpSource);
        // Tiers 3 and 5; the open offer has most of its cards on 3.
        var tiers = ((IEnumerable<dynamic>)model.TimewarpTiers).ToList();
        Assert.Equal([3, 5], tiers.Select(t => (int)t.Tier));
        Assert.Equal([true, false], tiers.Select(t => (bool)t.IsSelected));

        // Rankable letters by place, the wide interval after them; the shared first word is dropped from the names.
        var rows = Rows((object)model, "rows");
        Assert.Equal(["Musician", "Cyclone", "Sunbather"], rows.Select(r => (string)r.Name));
        Assert.Equal(["S", "B", "A"], rows.Select(r => (string)r.Letter));
        Assert.Equal([3.62.ToString("0.00"), 4.21.ToString("0.00"), 3.95.ToString("0.00")], rows.Select(r => (string)r.Place));
        Assert.Equal("Timewarped Musician", (string)rows[0].FullName);
        Assert.Equal(["PIRATE", "ELEMENTAL", "QUILBOAR"], rows.Select(r => (string)r.Tribe));
        // Every board's numbers, the player's tribe having none: marked.
        Assert.Equal([string.Empty, "all boards", string.Empty], rows.Select(r => (string)r.Mark));
        // Too wide to rank by: dimmed.
        Assert.Equal([false, false, true], rows.Select(r => (bool)r.Rough));
        // In the tavern now: the bar, and the first line of the enlarged card's caption.
        Assert.Equal([false, true, false], rows.Select(r => (bool)r.InShop));
        Assert.StartsWith("In the tavern now\nB · average place " + 4.21.ToString("0.00") + " · 120 games", (string)rows[1].Caption, StringComparison.Ordinal);

        var few = Assert.Single(Rows((object)model, "few"));
        Assert.Equal(("Stray Cat", string.Empty, "–", "Not enough data"), ((string)few.Name, (string)few.Letter, (string)few.Place, (string)few.Medal));
        Assert.True((bool)few.Graded);
        Assert.Equal("Not enough data: 4 games", (string)few.Caption);

        model.SelectTimewarpTier.Execute(5);
        Assert.Equal(["Giant"], Rows((object)model, "rows").Select(r => (string)r.Name));
        Assert.Equal(["ALL"], Rows((object)model, "rows").Select(r => (string)r.Tribe));
        Assert.Empty(Rows((object)model, "few"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_list_is_rebuilt_only_when_its_inputs_change(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var timewarp = Timewarp();
        var model = Model(wpf, View(timewarp));
        var rows = model.TimewarpRows;
        Show(model, View(timewarp));
        Assert.Same(rows, model.TimewarpRows);

        // The tracker hands a new pool list when the board's tribe changes (here the mixed boards have numbers of their
        // own): rebuilt.
        Show(model, View(timewarp with { Table = new BgTableTribe("BEAST", 2, 5), Pool = [.. timewarp.Pool.Select(c => c with { AllTribes = false })] }));
        Assert.NotSame(rows, model.TimewarpRows);
        Assert.All(Rows((object)model, "rows"), r => Assert.Equal(string.Empty, (string)r.Mark));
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
        Assert.All(Rows((object)model, "rows"), r => Assert.Equal(string.Empty, (string)r.Mark));
    }

    [Theory]
    [InlineData(true, OwnStatsState.Offline, "Can't reach Hearthpulse: tiers aren't loaded.")]
    [InlineData(false, OwnStatsState.Offline, "Can't reach Hearthpulse: tiers aren't loaded.")]
    [InlineData(true, OwnStatsState.NotPublished, "No stats yet: tiers appear once enough games are played.")]
    [InlineData(false, OwnStatsState.NotPublished, "No stats yet: tiers appear once enough games are played.")]
    [InlineData(true, OwnStatsState.NotConfigured, "The Hearthpulse stats pool isn't set up: no tiers.")]
    [InlineData(false, OwnStatsState.Rebuilding, "The stats are being recounted: tiers will be back soon.")]
    [InlineData(true, OwnStatsState.NoWindow, "No stats for this patch yet: tiers appear once enough games are played.")]
    [InlineData(false, OwnStatsState.Unsupported, "This version of the app can't read these stats: update Hearthpulse.")]
    public void Without_the_pools_numbers_a_line_says_why_and_the_cards_go_by_name(bool wpf, OwnStatsState state, string line)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf, View(Timewarp(state)));

        Assert.True((bool)model.ShowTimewarpPool);
        Assert.Equal(line, (string)model.TimewarpState);
        Assert.Equal(string.Empty, (string)model.TimewarpSource);
        var rows = Rows((object)model, "rows");
        Assert.Equal(["Cyclone", "Musician", "Stray Cat", "Sunbather"], rows.Select(r => (string)r.Name));
        // No medal, no place, no dash in place of a number of its own.
        Assert.All(rows, r => Assert.False((bool)r.Graded));
        Assert.All(rows, r => Assert.Equal(string.Empty, (string)r.Place));
        Assert.Empty(Rows((object)model, "few"));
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
    public void The_chevron_folds_the_list_and_the_russian_names_lose_their_shared_word(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var russian = new BgTimewarpView(new BgTableTribe("ELEMENTAL", 4, 6), [],
            [Card("TW_MUSICIAN", "Хрономальный музыкант", 3, "S", 3.6), Card("TW_CAT", "Хрономальная бродячая кошка", 3, "A", 3.9)])
        { State = OwnStatsState.Ok };
        var model = Model(wpf, View(russian));
        Assert.Equal(["музыкант", "бродячая кошка"], Rows((object)model, "rows").Select(r => (string)r.Name));
        Assert.Equal("Ваш стол: Элементали", (string)model.TimewarpBoard);

        Assert.False((bool)model.TimewarpCollapsed);
        Assert.Equal(("\U000F0143", "Свернуть список"), ((string)model.TimewarpToggleGlyph, (string)model.TimewarpToggleTip));
        model.ToggleTimewarp.Execute(null);
        Assert.True((bool)model.TimewarpCollapsed);
        Assert.Equal(("\U000F0140", "Развернуть список"), ((string)model.TimewarpToggleGlyph, (string)model.TimewarpToggleTip));
    }
}
