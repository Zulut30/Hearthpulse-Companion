using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The WPF overlay in play, laid out for real: no panel on another or on End Turn, and the mouse left to the game
/// everywhere but over what is pressed or scrolled. The Avalonia twin: <see cref="OverlayPlayAvaloniaTests"/>.
/// </summary>
public sealed class OverlayPlayTests
{
    [Theory]
    [MemberData(nameof(OverlayPlay.Screens), MemberType = typeof(OverlayPlay))]
    public void No_panel_of_a_full_game_lies_on_another_or_on_end_turn(int width, double scale, bool open, DeckStyle look) => WpfThread.RunThemed(() =>
    {
        foreach (var secrets in new[] { true, false })
        {
            var (window, root) = Overlay(OverlayPlay.Constructed(secrets), CardDb.Empty, OverlayPlay.Settings(scale, open, look), width);
            var panels = Boxes(root);
            Assert.Empty(new[] { "deck", "opponent", "counters", "turn-timer", "turn-timer-opponent", "graveyard" }.Except(panels.Keys));
            Assert.Equal(secrets, panels.ContainsKey("secrets"));
            // The archetype's opened details take the place of the opponent's counters where they reach it.
            Assert.True(open || panels.ContainsKey("counters-opponent"));
            // The numbers stand apart from the lists in the capsules alone.
            Assert.Equal(look == DeckStyle.Capsules, panels.ContainsKey("opponent-deck-count"));
            // The opened Graveyard takes the likely deck's column, and so do the Secrets where no list fits beside them.
            Assert.Equal(!open && (!secrets || OverlayPlay.FitsBesideSecrets(width, scale)), panels.ContainsKey("opponent-deck"));

            // The deck goes round End Turn and the timers row by row, the Graveyard is a token with a sheet under it.
            Assert.True(panels.Remove("deck") && panels.Remove("graveyard"));
            foreach (var row in Descendants<CardRow>(Panel(root, "deck")).Where(r => r.ActualHeight > 0))
            {
                panels[$"deck row {panels.Count}"] = BoxOf(row, root);
            }

            panels["graveyard token"] = BoxOf(Descendants<Button>(Panel(root, "graveyard")).First(), root);
            // The sheet the player opened lies on the Secrets where there is no room beside them.
            if (open && (!secrets || OverlayPlay.FitsBesideSecrets(width, scale)))
            {
                panels["graveyard sheet"] = BoxOf(Descendants<Border>(Panel(root, "graveyard")).Single(b => b.Name == "Details"), root);
            }

            var met = OverlayPlay.Meetings(panels);
            Assert.True(met.Length == 0, met);
            Assert.All(OverlayPlay.Over(OverlayPlay.EndTurn(width)), p => Assert.Equal(MouseZone.None, window.ZoneAt(new Point(p.X, p.Y))));
        }
    });

    [Theory]
    [InlineData(1920, 1.0)]
    [InlineData(1440, 1.0)]
    [InlineData(1920, 1.6)]
    [InlineData(1440, 1.6)]
    public void No_panel_of_a_full_battlegrounds_combat_lies_on_another_or_on_the_leaderboard(int width, double scale) => WpfThread.RunThemed(() =>
    {
        var cards = BgLobbyPanelTests.SeasonCards();
        var settings = OverlayPlay.Settings(scale, open: false);
        var (_, root) = Overlay(BgHubScenes.Crowded(cards), cards, settings, width);
        var panels = Boxes(root);
        Assert.Empty(new[] { "bg-hub", "bg-turn", "bg-counters", "odds" }.Except(panels.Keys));
        Assert.True(OverlayPlay.Meetings(panels) is { Length: 0 }, OverlayPlay.Meetings(panels));

        var left = LeaderboardGeometry.Left(width, 1080);
        var board = new OverlayPlay.Box(left, settings.LeaderboardTop * 1080, left + (settings.LeaderboardWidth * 1080), (settings.LeaderboardTop + (8 * settings.LeaderboardSlotHeight)) * 1080);
        var tokens = Descendants<CounterWrap>(Panel(root, "bg-counters")).Single().Children.Cast<FrameworkElement>().Select(t => BoxOf(t, root)).ToList();
        Assert.Equal(6, tokens.Count);
        Assert.All(tokens, t => Assert.False(t.Meets(board), $"{t} on {board}"));
        Assert.DoesNotContain(panels, p => p.Key != "bg-counters" && p.Value.Meets(board));
    });

    /// <summary>Hearthstone Deck Tracker's rule: a card, a counter, a clock is read under the mouse and clicked through; what is pressed takes the mouse.</summary>
    [Fact]
    public void The_mouse_is_the_games_over_everything_that_is_only_read() => WpfThread.RunThemed(() =>
    {
        var (window, root) = Overlay(OverlayPlay.Constructed(), CardDb.Empty, OverlayPlay.Settings(1, open: false), 1920);
        MouseZone At(FrameworkElement e) => window.ZoneAt(e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), root));

        Assert.Equal(("deck", MouseZone.Hover), ("deck", At(Descendants<CardRow>(Panel(root, "deck")).First())));
        Assert.Equal(("opponent", MouseZone.Hover), ("opponent", At(Descendants<CardRow>(Panel(root, "opponent")).First())));
        Assert.Equal(("counters", MouseZone.Hover), ("counters", At((FrameworkElement)Descendants<CounterWrap>(Panel(root, "counters")).Single().Children[0])));
        Assert.NotEqual(MouseZone.Click, At(Panel(root, "turn-timer")));
        Assert.NotEqual(MouseZone.Click, At(Panel(root, "turn-timer-opponent")));
        Assert.NotEqual(MouseZone.Click, At(Panel(root, "opponent-deck-count")));
        Assert.Equal(MouseZone.Click, At(Descendants<Button>(Panel(root, "graveyard")).First()));
        Assert.Equal(MouseZone.None, window.ZoneAt(new Point(960, 540)));
    });

    [Fact]
    public void A_row_and_a_counter_answer_the_mouse_the_overlay_does_not_take() => WpfThread.RunThemed(() =>
    {
        var (window, root) = Overlay(OverlayPlay.Constructed(), CardDb.Empty, OverlayPlay.Settings(1, open: false), 1920);
        var row = Descendants<CardRow>(Panel(root, "deck")).First();
        window.HoverAt(row.TranslatePoint(new Point(40, 10), root));
        Assert.True(row.Lit);

        var hover = new OverlayHover();
        var token = (FrameworkElement)Descendants<CounterWrap>(Panel(root, "counters")).Single().Children[1];
        var hit = root.InputHitTest(token.TranslatePoint(new Point(20, 20), root)) as DependencyObject;
        var now = DateTime.UtcNow;
        hover.Tick(hit, window.ViewModel, now);
        Assert.Null(window.ViewModel.CounterOpen);
        hover.Tick(hit, window.ViewModel, now + OverlayHover.CounterDelay);
        Assert.Equal("spells-cast", window.ViewModel.CounterOpen?.Id);
        hover.Tick(null, window.ViewModel, now + (OverlayHover.CounterDelay * 2));
        Assert.Null(window.ViewModel.CounterOpen);

        window.HoverAt(null);
        Assert.False(row.Lit);
    });

    /// <summary>The open Library takes the wheel and the clicks of its own box alone; a card in it opens the big one.</summary>
    [Fact]
    public void The_open_library_scrolls_and_shows_the_big_card() => WpfThread.RunThemed(() =>
    {
        var cards = BgLobbyPanelTests.SeasonCards();
        var settings = new AppSettings { BgHubTab = OverlayViewModel.HubLibrary };
        var (window, root) = Overlay(BgHubScenes.Crowded(cards), cards, settings, 1920);
        for (var tier = 1; tier <= 7; tier++)
        {
            window.ViewModel.ShowHubTier.Execute(tier);
        }

        Settle(root, 1920);
        var list = (FrameworkElement)Descendants<BgHubPanel>(root).Single().FindName("LibraryList");
        var scroll = Descendants<ScrollViewer>(list).First();
        Assert.True(scroll.ScrollableHeight > 0);
        var spot = list.TranslatePoint(new Point(60, 80), root);
        Assert.Equal(MouseZone.Click, window.ZoneAt(spot));
        scroll.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.MouseWheelEvent });
        Settle(root, 1920);
        Assert.True(scroll.VerticalOffset > 0);
        Assert.Contains(Descendants<FrameworkElement>(list), e => CardPreview.GetCardId(e) is { Length: > 0 });
        Assert.Equal(MouseZone.None, window.ZoneAt(new Point(list.TranslatePoint(default, root).X - 40, 700)));
    });

    /// <summary>The opponent's last board stands where these panels are while the mouse is on the leaderboard.</summary>
    [Fact]
    public void Panels_round_the_board_fade_while_the_mouse_is_on_the_leaderboard() => WpfThread.RunThemed(() =>
    {
        var cards = BgLobbyPanelTests.SeasonCards();
        var (window, root) = Overlay(BgHubScenes.Crowded(cards), cards, new AppSettings(), 1920);
        window.ViewModel.HoverLeaderboard(1);
        Assert.Equal(0.3, Opacity("odds"));
        Assert.Equal(0.3, Opacity("bg-counters"));
        Assert.Equal(0.3, Opacity("bg-hub"));
        window.ViewModel.HoverLeaderboard(0);
        Assert.Equal(1, Opacity("odds"));

        double Opacity(string id) => ((UIElement)Panel(root, id).Content).Opacity;
    });

    private static (OverlayWindow Window, FrameworkElement Root) Overlay(LiveSnapshot moment, CardDb cards, AppSettings settings, int width)
    {
        var model = new OverlayViewModel();
        var window = new OverlayWindow(model, settings);
        var root = (FrameworkElement)window.Content;
        // The window is never put on screen: it learns its panels when loaded, so it is told it was.
        window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        // In a live visual tree, never shown: elements are visible to the hit test only there. It goes with the thread's dispatcher.
        window.Content = null;
        root.DataContext = model;
        TextElement.SetFontFamily(root, window.FontFamily);
        _ = new HwndSource(new HwndSourceParameters("overlay in play", width, 1080) { WindowStyle = 0 }) { RootVisual = root };
        model.Update(moment, cards, settings, null);
        window.LayOutFor(width, 1080);
        Settle(root, width);
        return (window, root);
    }

    private static void Settle(FrameworkElement root, int width)
    {
        // The panels take their height and make room for each other after a layout pass, so there are a few.
        for (var pass = 0; pass < 5; pass++)
        {
            root.Measure(new Size(width, 1080));
            root.Arrange(new Rect(0, 0, width, 1080));
            var frame = new DispatcherFrame();
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            root.UpdateLayout();
        }
    }

    private static Dictionary<string, OverlayPlay.Box> Boxes(FrameworkElement root) =>
        Descendants<MovablePanel>(root).Where(p => p is { Visibility: Visibility.Visible, ActualWidth: > 0, ActualHeight: > 0 }).ToDictionary(p => p.Id, p => BoxOf(p, root));

    private static OverlayPlay.Box BoxOf(FrameworkElement e, Visual root)
    {
        var at = e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));
        return new(at.Left, at.Top, at.Right, at.Bottom);
    }

    private static MovablePanel Panel(DependencyObject root, string id) => Descendants<MovablePanel>(root).Single(p => p.Id == id);

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found)
            {
                yield return found;
            }

            foreach (var deeper in Descendants<T>(child))
            {
                yield return deeper;
            }
        }
    }
}
