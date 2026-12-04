using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;
using WpfGeometry = Hearthpulse.App.Overlay.LeaderboardGeometry;
using AvaGeometry = Hearthpulse.UI.Overlay.LeaderboardGeometry;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The badges beside the Battlegrounds leaderboard tiles ("bg-badges", task TASK-2026-12-02 AC2): every player's tavern
/// tier, the player's own too, and the main tribe of the board last seen from the lobby rows, placed on the calibrated
/// tiles, hidden while the mouse is on the leaderboard, in both compiled overlays.
/// </summary>
public sealed class BgBadgesTests
{
    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
        [
          {"id":"BG_MURLOC","dbfId":21,"name":"Murloc","type":"MINION","races":["MURLOC"]},
          {"id":"BG_BEAST","dbfId":22,"name":"Beast","type":"MINION","races":["BEAST"]},
          {"id":"BG_DRAGON","dbfId":23,"name":"Dragon","type":"MINION","races":["DRAGON"]},
          {"id":"BG_AMALGAM","dbfId":24,"name":"Amalgam","type":"MINION","races":["ALL"]},
          {"id":"BG_NEUTRAL","dbfId":25,"name":"Neutral","type":"MINION"},
          {"id":"HERO_ME","dbfId":26,"name":"Me","type":"HERO"}
        ]
        """)));

    private static BgMinion M(string cardId) => new(cardId, cardId, 2, 2, Golden: false, TechLevel: 1, Keywords: []);

    private static BattlegroundsView Lobby(IReadOnlyList<BgOpponent> opponents, bool duos = false, bool heroSelection = false, int turn = 7, IReadOnlyList<BgMinion>? board = null) =>
        new(turn, 3, 6, "HERO_ME", 20, 0, 2, duos, false, heroSelection, [], ["DRAGON", "BEAST", "MURLOC"], true, opponents, [], [], board ?? [M("BG_BEAST")], null, 0, [], []);

    private static dynamic Badge(dynamic model, int place) => ((IEnumerable<dynamic>)model.BgBadges).Single(b => (int)b.Place == place);

    private static LiveSnapshot Live(BattlegroundsView view) => LiveSnapshot.Empty with { Battlegrounds = view, InGame = true, HearthstoneRunning = true };

    private static readonly BgOpponent Murlocs = new(2, "HERO_A", "Alice", 20, 0, 4, 1, false, 0,
        [M("BG_MURLOC"), M("BG_MURLOC"), M("BG_MURLOC"), M("BG_AMALGAM"), M("BG_BEAST"), M("BG_BEAST")], 6, "Win", 3, false);

    private static readonly BgOpponent Tie = new(3, "HERO_B", "Bob", 15, 0, 3, 3, false, 0, [M("BG_BEAST"), M("BG_DRAGON"), M("BG_NEUTRAL")], 5, "Loss", 2, false);

    private static readonly BgOpponent Unseen = new(4, "HERO_C", "Cid", 30, 0, 2, 4, false, 0, [], 0, null, 0, false);

    private static readonly BgOpponent Amalgams = new(6, "HERO_E", "Eve", 12, 0, 5, 5, false, 0, [M("BG_AMALGAM"), M("BG_NEUTRAL")], 4, "Win", 1, false);

    private static readonly BgOpponent Dead = new(5, "HERO_D", "Dee", 0, 0, 5, 8, true, 0, [M("BG_DRAGON"), M("BG_DRAGON")], 4, "Win", 9, false);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Badges_say_what_the_lobby_rows_say_for_every_player_still_in_the_player_too(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        model.Update(Live(Lobby([Murlocs, Tie, Unseen, Amalgams, Dead])), Cards, settings, null);

        Assert.True((bool)model.ShowBgBadges);
        var badges = ((IEnumerable<dynamic>)model.BgBadges).ToList();
        // The player is second on the leaderboard and has a badge too (the owner pointed at all eight portraits); the player
        // who is out has none.
        Assert.Equal([1, 2, 3, 4, 5], badges.Select(b => (int)b.Place));
        Assert.Equal([4, 3, 3, 2, 5], badges.Select(b => (int)b.Tier));

        // One count for the lobby panels and the badges: every badge repeats its player's lobby row.
        var rows = ((IEnumerable<dynamic>)model.LobbyRows).ToDictionary(r => (int)r.Place);
        foreach (var badge in badges)
        {
            Assert.Equal((int)rows[(int)badge.Place].Tier, (int)badge.Tier);
        }

        // Three murlocs and the amalgam of six: the murloc medallion, its words for UI Automation. One minion of a tribe is
        // enough (the player's beast; P5: a turn-one board has one minion), and a tie goes to the lobby's first tribe. No
        // fight yet, or amalgams and neutrals only: the shield alone.
        Assert.Equal(["MURLOC", "BEAST", "DRAGON", "", ""], badges.Select(b => (string)b.TribeKey));
        Assert.Equal(["Murlocs: 4 of 6", "Beasts: 1 of 1", "Dragons: 1 of 3", "", ""], badges.Select(b => (string)b.Tribe));
        Assert.Equal([true, true, true, false, false], badges.Select(b => (bool)b.HasTribe));
        Assert.All(badges, b => Assert.False((bool)b.Stale));

        // The hover popup names the same tribe the same way.
        model.HoverLeaderboard(1);
        Assert.Equal("Murlocs: 4 of 6", (string)model.Lobby.Tribe);
    }

    /// <summary>
    /// The game draws its own popup right of the leaderboard while the mouse is on any tile, the player's own too: the
    /// labels hide meanwhile and come back when the mouse leaves.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Badges_hide_while_the_mouse_is_on_the_leaderboard(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        model.Update(Live(Lobby([Murlocs, Tie])), Cards, settings, null);
        Assert.True((bool)model.ShowBgBadges);

        model.HoverLeaderboard(3);
        Assert.False((bool)model.ShowBgBadges);
        Assert.NotNull((object?)model.Lobby);

        // The player's own tile: no popup of ours, but the game's is there.
        model.HoverLeaderboard(2);
        Assert.False((bool)model.ShowBgBadges);
        Assert.Null((object?)model.Lobby);

        // The hero read from the game counts too.
        model.HoverLeaderboard(0);
        model.HoverLeaderboardHero("HERO_A", 0);
        Assert.False((bool)model.ShowBgBadges);

        model.HoverLeaderboardHero(null, 0);
        Assert.True((bool)model.ShowBgBadges);

        // A new snapshot while hovered keeps them hidden.
        model.HoverLeaderboard(1);
        model.Update(Live(Lobby([Murlocs, Tie with { TechLevel = 4 }])), Cards, settings, null);
        Assert.False((bool)model.ShowBgBadges);
        model.HoverLeaderboard(0);
        Assert.True((bool)model.ShowBgBadges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Badges_follow_a_fight_and_a_death_on_the_next_snapshot(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        model.Update(Live(Lobby([Unseen])), Cards, settings, null);
        Assert.Equal(string.Empty, (string)Badge(model, 4).TribeKey);

        var fought = Unseen with { LastBoard = [M("BG_BEAST"), M("BG_BEAST"), M("BG_NEUTRAL")], LastBoardTurn = 7, LastResult = "Win", TechLevel = 3 };
        model.Update(Live(Lobby([fought])), Cards, settings, null);
        var badge = Badge(model, 4);
        Assert.Equal(("BEAST", "Beasts: 2 of 3", 3), ((string)badge.TribeKey, (string)badge.Tribe, (int)badge.Tier));

        // Out of the game: that badge goes, the player's own stays.
        model.Update(Live(Lobby([fought with { Dead = true, Health = 0, Place = 8 }])), Cards, settings, null);
        Assert.Equal([2], ((IEnumerable<dynamic>)model.BgBadges).Select(b => (int)b.Place));
        Assert.True((bool)model.ShowBgBadges);

        // A language switch renames the tribe on the next snapshot.
        Loc.Instance.SetLanguage(Loc.Russian);
        try
        {
            model.Update(Live(Lobby([fought])), Cards, settings, null);
            Assert.Equal("Звери: 2 из 3", (string)Badge(model, 4).Tribe);
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    /// <summary>
    /// A board seen three turns ago or earlier is old news: its medallion fades from that turn on (one rebuild per turn, the
    /// rows themselves unchanged). The player's own board is the one on the table now and never fades.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_tribe_of_a_board_seen_three_turns_ago_fades_and_the_players_own_never(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        IReadOnlyList<BgMinion> beasts = [M("BG_BEAST"), M("BG_BEAST"), M("BG_DRAGON")];

        // Alice's board was seen on turn 6.
        foreach (var (turn, stale) in new[] { (6, false), (8, false), (9, true), (12, true) })
        {
            model.Update(Live(Lobby([Murlocs], turn: turn, board: beasts)), Cards, settings, null);
            Assert.Equal((stale, "MURLOC"), ((bool)Badge(model, 1).Stale, (string)Badge(model, 1).TribeKey));
            Assert.Equal((false, "BEAST", "Beasts: 2 of 3"), ((bool)Badge(model, 2).Stale, (string)Badge(model, 2).TribeKey, (string)Badge(model, 2).Tribe));
        }

        // One dragon seen on turn 5 fades as well; no tribe, nothing to fade.
        model.Update(Live(Lobby([Tie, Amalgams], turn: 12)), Cards, settings, null);
        Assert.Equal((true, "DRAGON"), ((bool)Badge(model, 3).Stale, (string)Badge(model, 3).TribeKey));
        Assert.Equal((false, string.Empty), ((bool)Badge(model, 5).Stale, (string)Badge(model, 5).TribeKey));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Badges_show_only_in_a_battlegrounds_game_after_the_hero_pick_with_their_setting(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();

        // On by default, but nothing before the view told where the leaderboard is.
        Assert.True(settings.ShowBgLeaderboardBadges);
        model.Update(Live(Lobby([Murlocs])), Cards, settings, null);
        Assert.False((bool)model.ShowBgBadges);
        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        Assert.True((bool)model.ShowBgBadges);

        model.Update(Live(Lobby([Murlocs], heroSelection: true)), Cards, settings, null);
        Assert.False((bool)model.ShowBgBadges);
        Assert.Empty((IEnumerable<dynamic>)model.BgBadges);

        settings.ShowBgLeaderboardBadges = false;
        model.Update(Live(Lobby([Murlocs])), Cards, settings, null);
        Assert.False((bool)model.ShowBgBadges);
        Assert.Empty((IEnumerable<dynamic>)model.BgBadges);

        settings.ShowBgLeaderboardBadges = true;
        model.Update(Live(Lobby([Murlocs])) with { InGame = false }, Cards, settings, null);
        Assert.False((bool)model.ShowBgBadges);
        model.Update(LiveSnapshot.Empty with { InGame = true, HearthstoneRunning = true }, Cards, settings, null);
        Assert.False((bool)model.ShowBgBadges);
        Assert.Empty((IEnumerable<dynamic>)model.BgBadges);

        model.Update(Live(Lobby([Murlocs])), Cards, settings, null);
        Assert.True((bool)model.ShowBgBadges);

        // No tier known yet: no empty shield for that place.
        model.Update(Live(Lobby([Murlocs, Unseen with { TechLevel = 0 }])), Cards, settings, null);
        Assert.Equal([1, 2], ((IEnumerable<dynamic>)model.BgBadges).Select(b => (int)b.Place));
    }

    /// <summary>
    /// The overlay calls <c>ArrangeLeaderboard</c> every 33 ms and pushes snapshots that often repeat: with the same
    /// inputs the badges stay the same list and nothing is raised, so the items control keeps its containers.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_same_snapshot_or_frame_leaves_the_badges_alone(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        model.Update(Live(Lobby([Murlocs, Tie, Dead])), Cards, settings, null);
        var badges = (object)model.BgBadges;
        Assert.Equal(3, ((IEnumerable<dynamic>)model.BgBadges).Count());

        var changes = new List<string?>();
        ((INotifyPropertyChanged)model).PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        for (var frame = 0; frame < 30; frame++)
        {
            model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        }

        // A frame with the same size and calibration raises nothing at all.
        Assert.Empty(changes);

        // The same snapshot again, and an equal new one.
        model.Update(Live(Lobby([Murlocs, Tie, Dead])), Cards, settings, null);
        model.Update(Live(Lobby([Murlocs with { }, Tie with { }, Dead with { }])), Cards, settings, null);
        Assert.DoesNotContain(nameof(WpfOverlay.BgBadges), changes);
        Assert.DoesNotContain(nameof(WpfOverlay.ShowBgBadges), changes);
        Assert.Same(badges, (object)model.BgBadges);

        // A real change still comes through on the next frame, in the same list: the items control replaces the badges
        // that changed and keeps the rest (a new list built all of them again).
        var tops = ((IEnumerable<dynamic>)model.BgBadges).Select(b => (double)b.Top).ToList();
        settings.LeaderboardTop = 0.2;
        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        Assert.Same(badges, (object)model.BgBadges);
        Assert.All(((IEnumerable<dynamic>)model.BgBadges).Select(b => (double)b.Top).Zip(tops), t => Assert.NotEqual(t.Second, t.First));

        // One lobby row changing replaces its badge alone.
        var kept = ((IEnumerable<object>)model.BgBadges).ToList();
        model.Update(Live(Lobby([Murlocs, Tie with { TechLevel = Tie.TechLevel + 1 }, Dead])), Cards, settings, null);
        var now = ((IEnumerable<object>)model.BgBadges).ToList();
        Assert.Equal(1, now.Zip(kept).Count(p => !ReferenceEquals(p.First, p.Second)));

        // Out of empty and into it the list is new and said to be, so bindings on the list itself look again.
        settings.ShowBgLeaderboardBadges = false;
        model.Update(Live(Lobby([Murlocs, Tie, Dead])), Cards, settings, null);
        Assert.Empty((IEnumerable<object>)model.BgBadges);
        Assert.Contains(nameof(WpfOverlay.BgBadges), changes);
        Assert.NotSame(badges, (object)model.BgBadges);
    }

    /// <summary>A frame outside Battlegrounds, and one with nothing new in a match, builds nothing: no list, no fingerprints.</summary>
    [Fact]
    public void Frames_with_nothing_new_allocate_nothing()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var settings = new AppSettings();
        var wpf = new WpfOverlay();
        var ava = new AvaOverlay();
        void Frame()
        {
            wpf.ArrangeLeaderboard(1920, 1080, settings);
            ava.ArrangeLeaderboard(1920, 1080, settings);
        }

        // Constructed or the menus: no Battlegrounds snapshot.
        var constructed = LiveSnapshot.Empty with { InGame = true, HearthstoneRunning = true };
        wpf.Update(constructed, Cards, settings, null);
        ava.Update(constructed, Cards, settings, null);
        Assert.Equal(0, Allocated(Frame));

        // A match with the badges up.
        wpf.Update(Live(Lobby([Murlocs, Tie, Dead])), Cards, settings, null);
        ava.Update(Live(Lobby([Murlocs, Tie, Dead])), Cards, settings, null);
        Frame();
        Assert.Equal(3, wpf.BgBadges.Count);
        Assert.Equal(3, ava.BgBadges.Count);
        Assert.Equal(0, Allocated(Frame));
    }

    /// <summary>Managed bytes this thread allocates over 100 calls of <paramref name="frame"/>, after a warm-up.</summary>
    private static long Allocated(Action frame)
    {
        for (var i = 0; i < 10; i++)
        {
            frame();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            frame();
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>Each badge stands beside its tile: right of the tile by the popup's gap, over the tile's height.</summary>
    [Theory]
    [InlineData(true, 1920, 240)]
    [InlineData(false, 1920, 240)]
    [InlineData(true, 1728, 144)]
    [InlineData(false, 1728, 144)]
    [InlineData(true, 1440, 0)]
    [InlineData(false, 1440, 0)]
    public void Badges_stand_beside_the_calibrated_tiles(bool wpf, double width, double leaderboardLeft)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        model.Update(Live(Lobby([Murlocs, Tie, Dead])), Cards, settings, null);
        model.ArrangeLeaderboard(width, 1080.0, settings);

        var slot = 0.69 / 8 * 1080;
        var badges = ((IEnumerable<dynamic>)model.BgBadges).ToList();
        Assert.All(badges, b => Assert.Equal(leaderboardLeft + ((0.10 + 0.012) * 1080), (double)b.Left, 6));
        Assert.All(badges, b => Assert.Equal(slot, (double)b.Height, 6));
        Assert.Equal(new[] { 162, 162 + slot, 162 + (2 * slot) }, badges.Select(b => (double)b.Top), new ToleranceComparer());

        // Recalibrated in the settings: the next frame moves them.
        settings.LeaderboardTop = 0.2;
        settings.LeaderboardWidth = 0.12;
        model.ArrangeLeaderboard(width, 1080.0, settings);
        badges = ((IEnumerable<dynamic>)model.BgBadges).ToList();
        Assert.Equal(216, (double)badges[0].Top, 6);
        Assert.Equal(leaderboardLeft + ((0.12 + 0.012) * 1080), (double)badges[0].Left, 6);

        // A bigger overlay scale shrinks the surface in overlay units: the badges follow it.
        model.ArrangeLeaderboard(width / 1.2, 1080.0 / 1.2, settings);
        Assert.Equal(216 / 1.2, (double)((IEnumerable<dynamic>)model.BgBadges).First().Top, 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Duos_badges_use_the_team_tiles(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var settings = new AppSettings();
        model.ArrangeLeaderboard(1920.0, 1080.0, settings);
        model.Update(Live(Lobby([Murlocs, Tie, Dead], duos: true)), Cards, settings, null);

        var expected = new[] { 0, 1, 2 }.Select(i => WpfGeometry.Tile(i, 1080, settings, duos: true)).ToList();
        var badges = ((IEnumerable<dynamic>)model.BgBadges).ToList();
        Assert.Equal(expected.Select(t => t.Top), badges.Select(b => (double)b.Top));
        Assert.Equal(expected.Select(t => t.Height), badges.Select(b => (double)b.Height));
    }

    /// <summary>One geometry in both builds, matching the formulas the popup and the guides used before it was shared.</summary>
    [Fact]
    public void Leaderboard_geometry_is_the_same_in_both_builds()
    {
        var settings = new AppSettings();
        foreach (var (width, height) in new[] { (1920.0, 1080.0), (1728.0, 1080.0), (1440.0, 1080.0), (1200.0, 1080.0), (2560.0, 1080.0) })
        {
            var left = Math.Max(0, (width - (height * 4.0 / 3.0)) / 2);
            Assert.Equal(left, WpfGeometry.Left(width, height));
            Assert.Equal(left, AvaGeometry.Left(width, height));
            Assert.Equal(left + ((settings.LeaderboardWidth + 0.012) * height), WpfGeometry.Beside(width, height, settings));
            Assert.Equal(WpfGeometry.Beside(width, height, settings), AvaGeometry.Beside(width, height, settings));
        }

        var slot = settings.LeaderboardSlotHeight * 1080;
        var tile = slot * (1 - 0.137);
        var spacing = slot * 8 * 0.137 / 3;
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal((162 + (slot * i), slot), WpfGeometry.Tile(i, 1080, settings, duos: false), new TileComparer());
            Assert.Equal((162 + (tile * i) + (spacing * (i / 2)), tile), WpfGeometry.Tile(i, 1080, settings, duos: true), new TileComparer());
            Assert.Equal(WpfGeometry.Tile(i, 1080, settings, duos: true), AvaGeometry.Tile(i, 1080, settings, duos: true));
            Assert.Equal(WpfGeometry.Tile(i, 1080, settings, duos: false), AvaGeometry.Tile(i, 1080, settings, duos: false));
        }

        // Duos: the eight tiles still end where the solo column ends.
        var last = WpfGeometry.Tile(7, 1080, settings, duos: true);
        Assert.Equal(162 + (8 * slot), last.Top + last.Height, 6);
    }

    /// <summary>
    /// The WPF badge layer with data (AC2): beside each tile still in, the player's own too, the tier shield 31 high with
    /// its number and, where a tribe is known, the medallion 28 four units right of it, both centred on the tile within 2
    /// units in solo and in Duos; no words on the screen (the tribe's are the medallion's name), a stale tribe faded, the
    /// mouse never taken.
    /// </summary>
    [Fact]
    public void Wpf_badges_draw_the_tier_shield_and_the_tribe_medallion_centred_on_their_tiles() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = new WpfOverlay();
        var settings = new AppSettings();
        model.ArrangeLeaderboard(1920, 1080, settings);
        var layer = new Hearthpulse.App.Overlay.BgBadgesLayer { DataContext = model };
        foreach (var duos in new[] { false, true })
        {
            // Alice's board was seen on turn 6: on turn 9 her murlocs fade.
            model.Update(Live(Lobby([Murlocs, Unseen, Dead], duos: duos, turn: 9)), Cards, settings, null);
            Settle(layer);

            Assert.False(layer.IsHitTestVisible);
            var items = Descendants<ContentPresenter>(layer).Where(p => p.Content is Hearthpulse.App.Overlay.BgBadge).ToList();
            Assert.Equal([1, 2, 4], items.Select(i => ((Hearthpulse.App.Overlay.BgBadge)i.Content).Place));
            Assert.All(items, i => Assert.Equal(240 + (0.112 * 1080), Canvas.GetLeft(i), 6));
            foreach (var item in items)
            {
                var badge = (Hearthpulse.App.Overlay.BgBadge)item.Content;
                var (top, height) = WpfGeometry.Tile(badge.Place - 1, 1080, settings, duos);
                var centre = top + (height / 2);
                var shield = Descendants<Hearthpulse.App.Overlay.BgIcon>(item).Single(i => i.Name == "Tier");
                Assert.Equal((badge.Tier, Hearthpulse.App.Overlay.BgIconSet.TierWidth(31), 31.0), (shield.Tier, shield.ActualWidth, shield.ActualHeight));
                Assert.Equal(badge.Tier, Assert.IsType<Hearthpulse.App.Overlay.TavernTierShield>(shield.Child).Tier);
                Assert.InRange(Middle(shield, layer), centre - 2, centre + 2);
                Assert.Equal(Loc.F("Overlay.BgIcon.Tier", badge.Tier), System.Windows.Automation.AutomationProperties.GetName(shield));

                // Alice's murlocs (faded) and the player's one beast (one minion of a tribe is enough, P5); Cid never fought.
                var medallion = Descendants<Hearthpulse.App.Overlay.TribeMedallion>(item).Single();
                Assert.Equal(badge.HasTribe, Visible(medallion, item));
                Assert.Equal(badge.Place != 4, badge.HasTribe);
                if (badge.HasTribe)
                {
                    Assert.Equal((badge.Place == 1 ? "MURLOC" : "BEAST", 28.0, 28.0), (medallion.Tribe, medallion.ActualWidth, medallion.ActualHeight));
                    Assert.InRange(Middle(medallion, layer), centre - 2, centre + 2);
                    Assert.Equal(4, medallion.TranslatePoint(default, shield).X - shield.ActualWidth, 6);
                    Assert.Equal(badge.Place == 1 ? "Murlocs: 4 of 6" : "Beasts: 1 of 1", System.Windows.Automation.AutomationProperties.GetName(medallion));
                    Assert.Equal(badge.Place == 1 ? 0.6 : 1.0, medallion.Opacity);
                }

                // On the screen only the tier's number, drawn on the shield: no "Tavern", no tribe or count in words.
                Assert.Empty(Descendants<TextBlock>(item).Where(t => Visible(t, item)).Select(t => t.Text));
            }
        }

        // Seen on this very turn, the medallion is whole.
        model.Update(Live(Lobby([Murlocs], turn: 6)), Cards, settings, null);
        Settle(layer);
        Assert.Equal(1.0, Descendants<Hearthpulse.App.Overlay.TribeMedallion>(layer).Single(m => m.Tribe == "MURLOC").Opacity);

        static double Middle(FrameworkElement element, UIElement root) => element.TranslatePoint(new Point(0, element.ActualHeight / 2), root).Y;
    });

    /// <summary>Lays the layer out on the 1920 x 1080 surface once its bindings attached (DataBind priority).</summary>
    private static void Settle(FrameworkElement layer)
    {
        layer.Measure(new Size(1920, 1080));
        layer.Arrange(new Rect(0, 0, 1920, 1080));
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        layer.UpdateLayout();
    }

    /// <summary>Visible in the layer: neither the element nor any parent up to <paramref name="root"/> is collapsed.</summary>
    private static bool Visible(DependencyObject element, DependencyObject root)
    {
        for (var e = element; e is not null && !ReferenceEquals(e, root); e = VisualTreeHelper.GetParent(e))
        {
            if (e is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    private sealed class ToleranceComparer : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) < 1e-6;

        public int GetHashCode(double obj) => 0;
    }

    private sealed class TileComparer : IEqualityComparer<(double Top, double Height)>
    {
        public bool Equals((double Top, double Height) x, (double Top, double Height) y) => Math.Abs(x.Top - y.Top) < 1e-6 && Math.Abs(x.Height - y.Height) < 1e-6;

        public int GetHashCode((double Top, double Height) obj) => 0;
    }
}
