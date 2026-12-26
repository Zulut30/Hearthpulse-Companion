using Hearthpulse.Core;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>The rules of a card row in the three looks (<see cref="CardRowLayout"/>).</summary>
public sealed class CardRowLayoutTests
{
    private static DeckTile Row(int copies, string rarity = "COMMON") =>
        new("X", "X", 1, copies == 0, rarity, string.Empty, false) { Copies = copies };

    /// <summary>Seven units a letter at the size asked: enough to tell one line from two.</summary>
    private static double Measure(string text) => text.Length * 7;

    [Fact]
    public void The_list_always_says_how_many_and_the_other_looks_only_past_one()
    {
        Assert.Equal(["0", "1", "2"], new[] { 0, 1, 2 }.Select(n => CardRowLayout.CountText(Row(n), DeckStyle.List)));
        Assert.Equal("★", CardRowLayout.CountText(Row(1, "LEGENDARY"), DeckStyle.List));
        Assert.Equal("0", CardRowLayout.CountText(Row(0, "LEGENDARY"), DeckStyle.List));
        foreach (var look in new[] { DeckStyle.Tiles, DeckStyle.Capsules })
        {
            Assert.Equal(["", "", "2"], new[] { 0, 1, 2 }.Select(n => CardRowLayout.CountText(Row(n), look)));
        }

        // The likely deck's played copies stand in every look
        Assert.All(Enum.GetValues<DeckStyle>(), look => Assert.Equal("1/2", CardRowLayout.CountText(new LikelyDeckTile("X", "X", 1, "RARE", "1/2", false), look)));
        Assert.Equal("2", CardRowLayout.CountText(new LikelyDeckTile("X", "X", 1, "RARE", "2", false), DeckStyle.Tiles));
    }

    [Fact]
    public void A_card_that_is_out_is_faint_even_when_legendary()
    {
        Assert.Equal(["RarityLegendary", "Faint", "Text"], new[] { Row(1, "LEGENDARY"), Row(0, "LEGENDARY"), Row(2) }.Select(row => CardRowLayout.InkKey(row)));
        // A tile lies on the board by itself: faint letters would not read there
        Assert.Equal("Muted", CardRowLayout.InkKey(Row(0), DeckStyle.Tiles));
        Assert.Equal(["RarityCommon", "RarityRare", "RarityEpic", "RarityLegendary"], new[] { "FREE", "RARE", "EPIC", "LEGENDARY" }.Select(r => CardRowLayout.RarityKey(Row(1, r))));
        Assert.True(CardRowLayout.HasGem(Row(1, "EPIC"), DeckStyle.Tiles));
        Assert.False(CardRowLayout.HasGem(Row(1), DeckStyle.Tiles));
        Assert.False(CardRowLayout.HasGem(Row(1, "EPIC"), DeckStyle.List));
    }

    [Fact]
    public void A_name_is_never_cut_it_takes_a_second_line_or_shrinks()
    {
        Assert.Equal(("Огненный шар", "", 14d), CardRowLayout.SetName("Огненный шар", 150, 34, 14, Measure));
        var (first, second, size) = CardRowLayout.SetName("Исследовательница Света и Тьмы", 150, 34, 14, Measure);
        Assert.Equal("Исследовательница Света и Тьмы", first + " " + second);
        Assert.NotEmpty(second);
        Assert.InRange(size, 12, 12.7);
        // One long word has nowhere to break
        var word = CardRowLayout.SetName("Перераспределительница", 100, 34, 14, Measure);
        Assert.Equal(("Перераспределительница", ""), (word.First, word.Second));
        Assert.True(word.Size * 22 / 2 <= 100.01);
    }

    [Theory]
    [InlineData(DeckStyle.List, 34)]
    [InlineData(DeckStyle.Tiles, 34)]
    [InlineData(DeckStyle.Capsules, 40)]
    public void Rows_give_up_height_before_the_list_scrolls(DeckStyle look, double full)
    {
        Assert.Equal(full, CardRowLayout.Fit(look, false, 15, 900));
        Assert.Equal(full, CardRowLayout.Fit(look, false, 30, double.PositiveInfinity));
        Assert.InRange((CardRowLayout.Fit(look, false, 30, 900) + CardRowLayout.Gap(look)) * 30, 890, 900.01);
        Assert.InRange((CardRowLayout.Fit(look, false, 40, 900) + CardRowLayout.Gap(look)) * 40, 890, 900.01);
        Assert.InRange(CardRowLayout.Fit(look, false, 58, 900), CardRowLayout.MinHeight, 16);
        // It scrolls all the same: then its rows are high enough to read
        Assert.Equal(CardRowLayout.CompactHeight, CardRowLayout.Fit(look, false, 90, 900));
    }

    [Theory]
    [InlineData(DeckStyle.List, 244, 34)]
    [InlineData(DeckStyle.List, 168, 22)]
    [InlineData(DeckStyle.Tiles, 260, 34)]
    [InlineData(DeckStyle.Tiles, 184, 24)]
    [InlineData(DeckStyle.Capsules, 260, 40)]
    [InlineData(DeckStyle.Capsules, 184, 24)]
    public void The_parts_of_a_row_stand_apart(DeckStyle look, double width, double height)
    {
        foreach (var left in new[] { false, true })
        {
            var plan = CardRowLayout.Plan(look, left, width, height, 10, 0, look == DeckStyle.Tiles);
            Assert.True(plan.CostX + plan.CostSize < plan.NameX);
            Assert.True(plan.NameX + plan.NameWidth <= plan.Count.X);
            Assert.True(plan.Count.X + plan.Count.Width <= (plan.Gem > 0 ? plan.GemX : width) + 0.01);
            Assert.True(plan.CostSize <= height && plan.Count.Height <= height);
            Assert.True(plan.ArtX + plan.ArtWidth <= width + 0.01);
        }
    }

    [Fact]
    public void A_lists_art_shows_only_past_the_name()
    {
        var plan = CardRowLayout.Plan(DeckStyle.List, false, 244, 34, 10, 0, gem: false);
        Assert.Equal(plan, plan.ArtAfter(plan.NameX + 40));
        var right = plan.ArtX + plan.ArtWidth;
        var beside = plan.ArtAfter(right - 40);
        Assert.Equal(right, beside.ArtX + beside.ArtWidth, 6);
        Assert.InRange(beside.ArtX + (beside.ArtWidth * 0.35), right - 40.01, right);
        Assert.Equal(0, plan.ArtAfter(right - 5).ArtWidth);
        Assert.Equal(0, plan.ArtAfter(right + 5).ArtWidth);
    }

    [Theory]
    [InlineData(DeckStyle.List, 34)]
    [InlineData(DeckStyle.Tiles, 34)]
    [InlineData(DeckStyle.Capsules, 40)]
    [InlineData(DeckStyle.Tiles, 20)]
    public void The_rows_own_number_keeps_off_the_name_and_the_copies(DeckStyle look, double height)
    {
        const double Note = 30;
        var plan = CardRowLayout.Plan(look, true, 218, height, 10, Note, look == DeckStyle.Tiles);
        var pad = look == DeckStyle.List ? 0 : CardRowLayout.NotePad;

        Assert.True(plan.NoteRight + pad <= plan.Count.X, $"{plan}");
        Assert.True(plan.NameX + plan.NameWidth <= plan.NoteRight - Note - pad, $"{plan}");
    }

    [Fact]
    public void The_list_is_the_look_until_the_player_picks_another()
    {
        Assert.Equal(DeckStyle.List, new AppSettings().DeckStyle);
        // A settings file from before the choice, with panels the player has moved and faded
        var old = AppSettings.FromJson("""{"OverlayScale":1.2,"OverlayOpacity":0.8,"Panels":{"deck":{"X":0.5,"Y":0.25,"Scale":1.1}}}""");
        Assert.Equal((DeckStyle.List, 1.2, 0.8), (old.DeckStyle, old.OverlayScale, old.OverlayOpacity));

        old.DeckStyle = DeckStyle.Capsules;
        var saved = AppSettings.FromJson(old.ToJson());
        Assert.Equal((DeckStyle.Capsules, 1.2, 0.8, 0.5), (saved.DeckStyle, saved.OverlayScale, saved.OverlayOpacity, saved.Panels["deck"].X));

        Assert.Equal(DeckStyle.List, AppSettings.FromJson("""{"DeckStyle":9}""").DeckStyle);
    }

    [Fact]
    public void The_overlay_follows_the_look_at_once()
    {
        var settings = new AppSettings();
        var overlay = new OverlayViewModel();
        overlay.FollowDeckStyle(settings);
        Assert.Equal((true, false, false, true), (overlay.DeckAsList, overlay.DeckAsTiles, overlay.DeckAsCapsules, overlay.SecretsOnPlate));

        var raised = new List<string?>();
        overlay.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        settings.DeckStyle = DeckStyle.Capsules;
        overlay.FollowDeckStyle(settings);
        Assert.Equal((false, false, true, false), (overlay.DeckAsList, overlay.DeckAsTiles, overlay.DeckAsCapsules, overlay.SecretsOnPlate));
        Assert.Contains(nameof(OverlayViewModel.DeckAsCapsules), raised);
        overlay.FollowDeckStyle(settings);
        Assert.Equal(raised.Count, raised.Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData(1920, 1, 260)]
    [InlineData(1728, 1, 199)]
    [InlineData(1440, 1, 184)]
    [InlineData(1200, 1.6, 184)]
    public void A_list_is_as_wide_as_the_room_beside_end_turn(double surface, double scale, double width) =>
        Assert.Equal(width, CardRowLayout.WidthAt(surface, scale));

    [Fact]
    public void Only_a_list_in_the_way_of_end_turn_goes_round_it()
    {
        Assert.True(CardRowLayout.HoleAt(1920, 1, 1660, 260, 133, 1, 45).IsNone);

        var hole = CardRowLayout.HoleAt(1440, 1, 1256, 184, 133, 1, 45);
        Assert.Equal(new RowHole(315, 412, 45), hole);

        // The turn timers stand left of the button, out of the list's way; a list that reaches them goes round them too.
        Assert.Equal(hole, CardRowLayout.HoleAt(1440, 1, 1256, 184, 133, 1, 45, timers: true));
        var clock = CardRowLayout.HoleAt(1200, 1.6, 700, 184, 80, 1, 45, timers: true);
        Assert.True((clock.Top + 80) * 1.6 <= 492 - (36 * 1.6) && (clock.Bottom + 80) * 1.6 >= 500 + (36 * 1.6), clock.ToString());
    }

    [Theory]
    [InlineData(DeckStyle.List, 30)]
    [InlineData(DeckStyle.Tiles, 30)]
    [InlineData(DeckStyle.Capsules, 30)]
    [InlineData(DeckStyle.List, 40)]
    public void Every_row_of_a_long_deck_stands_above_or_below_end_turn(DeckStyle style, int count)
    {
        var hole = new RowHole(330, 427, 45);

        var spread = CardRowLayout.Around(style, compact: false, count, room: 910, hole);
        var (row, above, total) = (spread.Row, spread.Above, spread.Total);

        Assert.Equal(count, spread.Places);
        Assert.InRange(row, CardRowLayout.MinHeight, CardRowLayout.Height(style, compact: false));
        Assert.True(above * (row + CardRowLayout.Gap(style)) <= hole.Top);
        Assert.InRange(above, 1, count - 1);
        Assert.True(total <= 910, $"{total}");
        // The list's plate ends with the last row above the button
        Assert.Equal(above * spread.Step, spread.AboveEnd);
    }

    [Fact]
    public void A_short_deck_above_end_turn_stands_as_it_is_and_its_footer_never_lies_on_the_button()
    {
        var hole = new RowHole(330, 427, 45);

        Assert.Equal((34d, 5, 175d), Of(5));
        Assert.Equal((34d, 9, 427d), Of(9));
        Assert.Null(CardRowLayout.Around(DeckStyle.List, compact: false, 5, 910, hole).AboveEnd);

        (double, int, double) Of(int count) =>
            CardRowLayout.Around(DeckStyle.List, compact: false, count, 910, hole) is var spread ? (spread.Row, spread.Above, spread.Total) : default;
    }

    [Fact]
    public void A_list_too_long_for_both_sides_of_end_turn_scrolls_past_it_and_no_row_goes_under()
    {
        // A 4:3 screen, the overlay at 1.4, 40 different cards
        var hole = new RowHole(180, 250, 45);
        const double room = 590;

        var spread = CardRowLayout.Around(DeckStyle.List, compact: false, 40, room, hole);

        Assert.True(spread.Places < 40);
        Assert.Equal(CardRowLayout.CompactHeight, spread.Row);
        var seen = new HashSet<int>();
        for (var offset = 0d; offset <= spread.Total - room; offset += 7)
        {
            for (var i = 0; i < 40; i++)
            {
                if (spread.Top(i, offset) is { } top)
                {
                    seen.Add(i);
                    var y = top - offset;
                    Assert.True(y >= 0 && y + spread.Row <= room && (y + spread.Row <= hole.Top || y >= hole.Bottom), $"row {i} at {y}, scrolled {offset}");
                }
            }
        }

        Assert.NotNull(spread.Top(39, spread.Total - room));
        Assert.Equal(40, seen.Count);
    }
}
