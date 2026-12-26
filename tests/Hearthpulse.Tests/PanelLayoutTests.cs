using Hearthpulse.Core;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>
/// Where a movable panel goes and how big it is, and which panel the pointer arms: what both overlays' MovablePanel
/// and tick did each on their own before Etalon Q5d moved it to shared code.
/// </summary>
public sealed class PanelLayoutTests
{
    [Theory]
    [InlineData(1.0, true, 1.05)]
    [InlineData(1.0, false, 0.95)]
    [InlineData(1.58, true, 1.6)]
    [InlineData(1.6, true, 1.6)]
    [InlineData(0.62, false, 0.6)]
    [InlineData(0.6, false, 0.6)]
    [InlineData(1.03, true, 1.08)]
    public void A_wheel_notch_changes_the_size_by_five_percent_within_the_limits(double scale, bool up, double next) =>
        Assert.Equal(next, PanelLayout.StepScale(scale, up));

    [Fact]
    public void A_fitted_panel_at_a_top_spot_runs_down_to_the_bottom_edge_less_the_gap()
    {
        // The deck at overlay scale 1.6: the surface is 675 high and the panel starts at 76.
        Assert.Equal(675 - 76 - PanelLayout.FitGap, PanelLayout.Room(76, 900, 1650, 252, 675, placed: false, growsUp: false, below: null));
    }

    [Fact]
    public void The_opponents_list_ends_above_the_counters_under_it_and_the_counters_grow_up_to_the_top()
    {
        // 4:3: the list from 76 down, the counters' tokens at the screen's edge from 976.
        Assert.Equal(976 - 76 - PanelLayout.FitGap, PanelLayout.Room(76, 1000, 0, 252, 1080, placed: false, growsUp: false, below: (8, 270, 976)));
        // Counters off to the side (16:9), or none: down to the screen's edge.
        Assert.Equal(1080 - 76 - PanelLayout.FitGap, PanelLayout.Room(76, 1000, 0, 252, 1080, placed: false, growsUp: false, below: (312, 574, 976)));
        Assert.Equal(1080 - 76 - PanelLayout.FitGap, PanelLayout.Room(76, 1000, 0, 252, 1080, placed: false, growsUp: false, below: null));
        // An opened counter at the bottom grows up to the screen's top.
        Assert.Equal(1028 - PanelLayout.FitGap, PanelLayout.Room(700, 328, 312, 262, 1080, placed: false, growsUp: true, below: null));
    }

    /// <summary>
    /// The counters' corner: 312 on 16:9 as in the approved picture, with the table on a wide screen, at the screen's edge
    /// on 4:3 and never past it, on the same spot of the screen at any overlay scale.
    /// </summary>
    [Theory]
    [InlineData(1920, 312)]
    [InlineData(2520, 612)]
    [InlineData(1728, 216)]
    [InlineData(1440, 8)]
    [InlineData(1350, 8)]
    public void The_counters_corner_follows_the_table_and_keeps_its_spot_at_any_overlay_scale(double screenWidth, double left)
    {
        foreach (var scale in new[] { 0.7, 1.0, 1.6 })
        {
            Assert.Equal(left, PanelLayout.CornerLeft(312, screenWidth / scale, scale) * scale, 6);
        }
    }

    [Fact]
    public void Counters_fill_rows_from_the_bottom_and_the_opponents_stand_in_columns_of_two_by_their_right_ends()
    {
        (double, double)[] sizes = [(100, 52), (120, 52), (90, 52)];
        var (mine, width, height) = CounterFlow.Place(sizes, rival: false);
        Assert.Equal([(0, 60), (110, 60), (0, 0)], mine);
        Assert.Equal((230.0, 112.0), (width, height));

        var (theirs, column, tall) = CounterFlow.Place(sizes, rival: true);
        Assert.Equal([(120, 0), (100, 60), (0, 0)], theirs);
        Assert.Equal((220.0, 112.0), (column, tall));

        Assert.Empty(CounterFlow.Place([], rival: false).Spots);
        // One wider than the row still stands, alone on its line.
        Assert.Equal((0, 0), CounterFlow.Place([(400, 52)], rival: false).Spots[0]);
    }

    [Fact]
    public void The_rows_of_counters_that_reach_the_leaderboard_start_right_of_it()
    {
        var sizes = Enumerable.Repeat((Width: 120.0, Height: 52.0), 6).ToList();
        var (spots, width, height) = CounterFlow.Place(sizes, rival: false, clear: 121, indent: 100);
        // Two rows stand under the leaderboard, the third beside it.
        Assert.Equal([(0, 120), (130, 120), (0, 60), (130, 60), (100, 0), (230, 0)], spots);
        Assert.Equal((350.0, 172.0), (width, height));
        Assert.Equal(CounterFlow.Place(sizes, rival: false).Spots[4], (0, 0));
    }

    [Theory]
    [InlineData(1920, 1.0)]
    [InlineData(1440, 1.0)]
    [InlineData(1920, 1.6)]
    [InlineData(1440, 1.6)]
    public void A_list_beside_the_players_stands_left_of_the_opponents_count(double screen, double scale)
    {
        var surface = screen / scale;
        Assert.Equal((276, CardRowLayout.Width), PanelLayout.LeftOfCount(276, surface, null));

        // A count in the list's way moves its right edge left of it and takes that much of its width, to the least a list has.
        var count = (Left: surface - 276 - 100, Right: surface - 276 - 48);
        var (right, width) = PanelLayout.LeftOfCount(276, surface, count);
        Assert.True(surface - right < count.Left);
        Assert.Equal(CardRowLayout.MinWidth, width);

        // One beside it changes nothing.
        Assert.Equal((276, CardRowLayout.Width), PanelLayout.LeftOfCount(276, surface, (surface - 268, surface - 216)));
        Assert.Equal((276, CardRowLayout.Width), PanelLayout.LeftOfCount(276, surface, (surface - 620, surface - 560)));
    }

    [Theory]
    [InlineData(1920, 1.0, 260)]
    [InlineData(1920, 1.6, 260)]
    [InlineData(1440, 1.0, 260)]
    [InlineData(1440, 1.4, 249)]
    [InlineData(1440, 1.6, 186)]
    public void The_opponents_list_narrows_only_where_the_panels_between_the_lists_need_it(double screen, double scale, double width) =>
        Assert.Equal(width, PanelLayout.OpponentWidth(screen / scale, scale));

    [Fact]
    public void A_list_right_of_the_secrets_narrows_and_gives_way_where_it_would_be_too_thin()
    {
        Assert.Equal(260, PanelLayout.RightOfSecrets(1644, 260, null));
        Assert.Equal(260, PanelLayout.RightOfSecrets(1644, 260, (1100, 1300)));
        Assert.Equal(248, PanelLayout.RightOfSecrets(1644, 260, (1180, 1390)));
        Assert.Null(PanelLayout.RightOfSecrets(1164, 260, (940, 1150)));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.6)]
    public void A_panel_left_of_end_turn_ends_above_the_button_and_the_opponents_timer(double scale)
    {
        var bottom = PanelLayout.AboveEndTurn(scale) * scale;
        Assert.True(bottom < 448 && bottom < 492 - (PanelLayout.TimerHeight * scale), $"{bottom}");
    }

    [Fact]
    public void A_fitted_panel_keeps_a_readable_floor_and_a_placed_one_only_the_screen_height()
    {
        Assert.Equal(PanelLayout.FitFloor, PanelLayout.Room(76, 700, 12, 232, 900, placed: false, growsUp: false, below: (12, 226, 160)));
        Assert.Equal(PanelLayout.FitFloor, PanelLayout.Room(860, 40, 12, 232, 900, placed: false, growsUp: false, below: null));
        // A panel the player placed low is moved up by KeepInside, never shortened to the room under it.
        Assert.Equal(900 - (2 * PanelLayout.FitGap), PanelLayout.Room(800, 40, 12, 232, 900, placed: true, growsUp: false, below: (12, 226, 860)));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(10, true)]
    [InlineData(25.9, true)]
    [InlineData(26, false)]
    [InlineData(30, false)]
    [InlineData(500, false)]
    public void The_name_tag_goes_under_a_panel_with_no_room_above_it(double top, bool below)
    {
        var (x, y, under, right) = PanelLayout.TagSpot(400, top, 300, 200, 250, 19, 1, 1920, 1080);
        Assert.Equal(below, under);
        Assert.False(right);
        // Under the panel the strip starts 1 below it: its 19-unit row keeps to the strip's bottom, 8 under the panel.
        Assert.Equal(below ? 201 : -26, y);
        Assert.Equal(-4, x);
        Assert.True(top + y >= 0);
    }

    [Fact]
    public void A_scaled_tag_keeps_its_gaps_at_its_scale()
    {
        // WPF scales the tag with the panel: at 150 % the strip is 39 high and reaches 6 past the left edge.
        Assert.Equal((-6, -39, false, false), PanelLayout.TagSpot(400, 500, 300, 200, 250, 28.5, 1.5, 1920, 1080));
        Assert.Equal((-6, 201.5, true, false), PanelLayout.TagSpot(400, 30, 300, 200, 250, 28.5, 1.5, 1920, 1080));
    }

    [Theory]
    [InlineData(1440)]
    [InlineData(1920)]
    [InlineData(2520)]
    public void The_name_tag_of_a_panel_at_the_right_edge_lines_up_with_its_right_side(double surfaceWidth)
    {
        // The session panel's default spot: top right, 12 from the edge, 10 from the top.
        const double width = 220;
        var left = surfaceWidth - 12 - width;
        var (x, y, below, right) = PanelLayout.TagSpot(left, 10, width, 120, 330, 19, 1, surfaceWidth, 1080);
        Assert.True(below);
        Assert.True(right);
        Assert.Equal(width + 4 - 330, x);
        Assert.InRange(left + x, 0, surfaceWidth - 330);
        Assert.Equal(121, y);

        // In the middle of the screen it stays above the panel at its left edge, as before.
        Assert.Equal((-4, -26, false, false), PanelLayout.TagSpot(surfaceWidth / 2, 500, width, 120, 330, 19, 1, surfaceWidth, 1080));
    }

    [Fact]
    public void No_part_of_the_name_tag_leaves_the_surface()
    {
        // A tag wider than a narrow panel at the left edge: it would start left of the screen.
        Assert.Equal(0, PanelLayout.TagSpot(0, 500, 60, 40, 330, 19, 1, 1920, 1080).X);
        // A tag wider than the panel, the panel pinned to the right edge: lined up right, it still fits.
        var (x, _, _, right) = PanelLayout.TagSpot(1900, 500, 20, 40, 330, 19, 1, 1920, 1080);
        Assert.True(right);
        Assert.Equal(1920 - 330, 1900 + x);
        // A panel as tall as the screen at its top: no room above or under it, so the tag goes inside at its top.
        var (_, y, below, _) = PanelLayout.TagSpot(400, 0, 300, 1080, 250, 19, 1, 1920, 1080);
        Assert.False(below);
        Assert.Equal(4, y);
        // Near the bottom with no room above either: inside too, never past the bottom.
        Assert.Equal(4, PanelLayout.TagSpot(400, 10, 300, 1060, 250, 19, 1, 1920, 1080).Y);
        // A tag wider than the whole surface starts at its left edge.
        Assert.Equal(0, 10 + PanelLayout.TagSpot(10, 500, 60, 40, 3000, 19, 1, 1920, 1080).X);
    }

    [Fact]
    public void A_saved_placement_gives_a_spot_and_a_size_on_any_surface()
    {
        var placement = new PanelPlacement { X = 0.25, Y = 0.5, Scale = 1.2 };
        Assert.Equal((480, 540), PanelLayout.PlacedSpot(placement, 1920, 1080));
        Assert.Equal((640, 720), PanelLayout.PlacedSpot(placement, 2560, 1440));
        Assert.Equal(1.2, PanelLayout.PlacedScale(placement));
        Assert.Equal(1.6, PanelLayout.PlacedScale(new PanelPlacement { Scale = 9 }));
        Assert.Equal(0.6, PanelLayout.PlacedScale(new PanelPlacement { Scale = 0 }));

        // Saved back from where the panel is: fractions of the surface.
        var saved = PanelLayout.Placement(480, 540, 1920, 1080, 1.2);
        Assert.Equal((0.25, 0.5, 1.2), (saved.X, saved.Y, saved.Scale));
        // A surface not laid out yet saves the corner.
        var early = PanelLayout.Placement(480, 540, 0, 0, 1);
        Assert.Equal((0, 0), (early.X, early.Y));
    }

    [Fact]
    public void Only_a_panel_anchored_to_the_game_undoes_the_overlay_scale()
    {
        Assert.Equal(1.25, PanelLayout.DefaultMarginDivisor(gameAnchored: true, overlayScale: 1.25));
        Assert.Equal(1, PanelLayout.DefaultMarginDivisor(gameAnchored: false, overlayScale: 1.25));
        Assert.Equal(1, PanelLayout.DefaultMarginDivisor(gameAnchored: true, overlayScale: 0));
    }

    [Fact]
    public void A_panel_past_an_edge_comes_back_inside_and_one_larger_than_the_surface_sits_at_its_corner()
    {
        Assert.Equal((100, 200), PanelLayout.KeepInside(100, 200, 300, 400, 1920, 1080));
        Assert.Equal((1620, 680), PanelLayout.KeepInside(1800, 900, 300, 400, 1920, 1080));
        Assert.Equal((0, 0), PanelLayout.KeepInside(-50, -20, 300, 400, 1920, 1080));
        Assert.Equal((0, 0), PanelLayout.KeepInside(500, 500, 2500, 1200, 1920, 1080));
    }

    [Fact]
    public void A_drag_follows_the_pointer_snaps_to_edges_and_neighbours_and_stays_on_the_surface()
    {
        // Free space: the pointer's move, as is.
        Assert.Equal((600, 300), PanelLayout.DragSpot(500, 250, 100, 50, 200, 100, 1920, 1080, [], []));
        // Near the left edge: the gutter the default spots keep.
        Assert.Equal((PanelSnap.Gutter, 300), PanelLayout.DragSpot(500, 250, -480, 50, 200, 100, 1920, 1080, [], []));
        // Beside a neighbour that ends at 900: the spacing between default spots.
        var (left, _) = PanelLayout.DragSpot(500, 250, 405, 50, 200, 100, 1920, 1080, [(700, 900)], []);
        Assert.Equal(900 + PanelSnap.Spacing, left);
        // Dragged off the surface: kept on it.
        Assert.Equal((1720, 980), PanelLayout.DragSpot(500, 250, 5000, 5000, 200, 100, 1920, 1080, [], []));
        Assert.Equal((0, 0), PanelLayout.DragSpot(500, 250, -5000, -5000, 200, 100, 1920, 1080, [], []));
    }

    [Fact]
    public void A_look_is_never_fainter_than_the_least_opacity_and_no_look_is_opaque()
    {
        Assert.Equal(1, PanelLayout.LookOpacity(null));
        Assert.Equal(0.7, PanelLayout.LookOpacity(new PanelLook { Opacity = 0.7 }));
        Assert.Equal(PanelLook.MinOpacity, PanelLayout.LookOpacity(new PanelLook { Opacity = 0.05 }));
        Assert.Equal(1, PanelLayout.LookOpacity(new PanelLook { Opacity = 3 }));
    }

    [Fact]
    public void Shown_panels_and_full_size_placeholders_pull_a_drag_and_a_rows_label_does_not()
    {
        Assert.True(PanelLayout.PullsDrags(visible: true, width: 200, shown: true, editing: false, stretchedPlaceholder: false));
        Assert.True(PanelLayout.PullsDrags(visible: true, width: 200, shown: false, editing: true, stretchedPlaceholder: true));
        Assert.False(PanelLayout.PullsDrags(visible: true, width: 200, shown: false, editing: true, stretchedPlaceholder: false));
        Assert.False(PanelLayout.PullsDrags(visible: true, width: 200, shown: false, editing: false, stretchedPlaceholder: true));
        Assert.False(PanelLayout.PullsDrags(visible: false, width: 200, shown: true, editing: false, stretchedPlaceholder: true));
        Assert.False(PanelLayout.PullsDrags(visible: true, width: 0, shown: true, editing: false, stretchedPlaceholder: true));
    }

    [Fact]
    public void The_panel_under_the_pointer_arms_or_offers_its_lock_and_a_dragged_one_stays_armed()
    {
        var deck = new Panel("deck");
        var opponent = new Panel("opponent");
        var mulligan = new Panel("mulligan") { SitsOnGame = true };
        IArmablePanel[] panels = [deck, opponent, mulligan];
        var arming = new PanelArming();

        // Ctrl over the deck: only the deck takes the mouse and offers its lock.
        Assert.Equal((true, false), arming.Apply(panels, deck, editing: false, controlDown: true, unlocked: false));
        Assert.Equal((true, true), (deck.IsDragArmed, deck.OffersLock));
        Assert.Equal((false, false), (opponent.IsDragArmed, opponent.OffersLock));
        Assert.Contains("Overlay panel deck armed (Ctrl)", TestDataFolder.ReadLog(), StringComparison.Ordinal);

        // Unlocked panels arm without Ctrl, except one on the game's cards.
        Assert.Equal((true, false), arming.Apply(panels, opponent, editing: false, controlDown: false, unlocked: true));
        Assert.Equal((false, false), (deck.IsDragArmed, deck.OffersLock));
        Assert.True(opponent.IsDragArmed);
        Assert.Equal((false, false), arming.Apply(panels, mulligan, editing: false, controlDown: false, unlocked: true));
        Assert.Equal((false, false), (mulligan.IsDragArmed, mulligan.OffersLock));

        // A panel being dragged keeps the mouse wherever the pointer goes, until the button comes up.
        opponent.IsDragging = true;
        Assert.Equal((false, true), arming.Apply(panels, null, editing: false, controlDown: false, unlocked: false));
        Assert.True(opponent.IsDragArmed);
        // In layout mode every panel moves anyway: none is armed for it.
        Assert.Equal((false, true), arming.Apply(panels, null, editing: true, controlDown: false, unlocked: false));
        Assert.False(opponent.IsDragArmed);
    }

    private sealed class Panel(string id) : IArmablePanel
    {
        public string Id { get; } = id;

        public bool SitsOnGame { get; init; }

        public bool IsDragging { get; set; }

        public bool IsDragArmed { get; set; }

        public bool OffersLock { get; set; }
    }
}
