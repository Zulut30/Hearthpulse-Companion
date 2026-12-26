using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Presentation.Tests;

/// <summary>The Avalonia overlay in play with real text (<see cref="AvaloniaSkia"/>), as <see cref="OverlayPlayTests"/> checks the WPF one.</summary>
public sealed class OverlayPlayAvaloniaTests
{
    [Theory]
    [MemberData(nameof(OverlayPlay.Screens), MemberType = typeof(OverlayPlay))]
    public void No_panel_of_a_full_game_lies_on_another_or_on_end_turn(int width, double scale, bool open, DeckStyle look)
    {
        foreach (var secrets in new[] { true, false })
        {
            With(OverlayPlay.Constructed(secrets), CardDb.Empty, OverlayPlay.Settings(scale, open, look), width, (view, _) =>
            {
                var panels = Boxes(view);
                Assert.Empty(new[] { "deck", "opponent", "counters", "turn-timer", "turn-timer-opponent", "graveyard" }.Except(panels.Keys));
                Assert.Equal(secrets, panels.ContainsKey("secrets"));
                // The archetype's opened details take the place of the opponent's counters where they reach it.
                Assert.True(open || panels.ContainsKey("counters-opponent"));
                Assert.Equal(look == DeckStyle.Capsules, panels.ContainsKey("opponent-deck-count"));
                Assert.Equal(!open && (!secrets || OverlayPlay.FitsBesideSecrets(width, scale)), panels.ContainsKey("opponent-deck"));

                Assert.True(panels.Remove("deck") && panels.Remove("graveyard"));
                foreach (var row in Panel(view, "deck").GetVisualDescendants().OfType<CardRow>().Where(r => r.Bounds.Height > 0))
                {
                    panels[$"deck row {panels.Count}"] = BoxOf(row, view);
                }

                panels["graveyard token"] = BoxOf(Panel(view, "graveyard").GetVisualDescendants().OfType<Button>().First(), view);
                if (open && (!secrets || OverlayPlay.FitsBesideSecrets(width, scale)))
                {
                    panels["graveyard sheet"] = BoxOf(Panel(view, "graveyard").GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Details"), view);
                }

                var met = OverlayPlay.Meetings(panels);
                Assert.True(met.Length == 0, met);
                Assert.All(OverlayPlay.Over(OverlayPlay.EndTurn(width)), p => Assert.Equal(MouseZone.None, view.ZoneAt(new Point(p.X, p.Y))));
            });
        }
    }

    [Theory]
    [InlineData(1920, 1.0)]
    [InlineData(1440, 1.0)]
    [InlineData(1920, 1.6)]
    [InlineData(1440, 1.6)]
    public void No_panel_of_a_full_battlegrounds_combat_lies_on_another_or_on_the_leaderboard(int width, double scale)
    {
        var cards = BgLobbyPanelTests.SeasonCards();
        var settings = OverlayPlay.Settings(scale, open: false);
        With(BgHubScenes.Crowded(cards), cards, settings, width, (view, _) =>
        {
            var panels = Boxes(view);
            Assert.Empty(new[] { "bg-hub", "bg-turn", "bg-counters", "odds" }.Except(panels.Keys));
            Assert.True(OverlayPlay.Meetings(panels) is { Length: 0 }, OverlayPlay.Meetings(panels));

            var left = LeaderboardGeometry.Left(width, 1080);
            var board = new OverlayPlay.Box(left, settings.LeaderboardTop * 1080, left + (settings.LeaderboardWidth * 1080), (settings.LeaderboardTop + (8 * settings.LeaderboardSlotHeight)) * 1080);
            var tokens = Panel(view, "bg-counters").GetVisualDescendants().OfType<CounterWrap>().Single().Children.Select(t => BoxOf(t, view)).ToList();
            Assert.Equal(6, tokens.Count);
            Assert.All(tokens, t => Assert.False(t.Meets(board), $"{t} on {board}"));
            Assert.DoesNotContain(panels, p => p.Key != "bg-counters" && p.Value.Meets(board));
        });
    }

    [Fact]
    public void The_mouse_is_the_games_over_everything_that_is_only_read() =>
        With(OverlayPlay.Constructed(), CardDb.Empty, OverlayPlay.Settings(1, open: false), 1920, (view, _) =>
        {
            MouseZone At(Control e) => view.ZoneAt(Middle(e, view));

            var row = Panel(view, "deck").GetVisualDescendants().OfType<CardRow>().First();
            Assert.Equal(MouseZone.Hover, At(row));
            Assert.Equal(MouseZone.Hover, At(Panel(view, "opponent").GetVisualDescendants().OfType<CardRow>().First()));
            Assert.Equal(MouseZone.Hover, At(Panel(view, "counters").GetVisualDescendants().OfType<CounterWrap>().Single().Children[0]));
            Assert.NotEqual(MouseZone.Click, At(Panel(view, "turn-timer")));
            Assert.NotEqual(MouseZone.Click, At(Panel(view, "turn-timer-opponent")));
            Assert.NotEqual(MouseZone.Click, At(Panel(view, "opponent-deck-count")));
            var button = Panel(view, "graveyard").GetVisualDescendants().OfType<Button>().First();
            Assert.Equal(MouseZone.Click, At(button));
            Assert.Equal(MouseZone.None, view.ZoneAt(new Point(960, 540)));

            // What the host does with it: the window takes the mouse over the button and while a panel is dragged.
            Assert.False(view.TakeMouse(Middle(row, view), held: false));
            Assert.True(row.Lit);
            Assert.True(view.TakeMouse(Middle(button, view), held: false));
            Assert.False(row.Lit);
            Assert.True(view.TakeMouse(new Point(960, 540), held: true));
            Assert.False(view.TakeMouse(null, held: false));
        });

    [Fact]
    public void A_counter_opens_its_cards_once_the_mouse_rests_on_it() =>
        With(OverlayPlay.Constructed(), CardDb.Empty, OverlayPlay.Settings(1, open: false), 1920, (view, model) =>
        {
            var hover = new OverlayHover();
            var token = Panel(view, "counters").GetVisualDescendants().OfType<CounterWrap>().Single().Children[1];
            var hit = view.InputHitTest(token.TranslatePoint(new Point(20, 20), view)!.Value) as Visual;
            var now = DateTime.UtcNow;
            hover.Tick(hit, model, now);
            Assert.Null(model.CounterOpen);
            hover.Tick(hit, model, now + OverlayHover.CounterDelay);
            Assert.Equal("spells-cast", model.CounterOpen?.Id);
            hover.Tick(null, model, now + (OverlayHover.CounterDelay * 2));
            Assert.Null(model.CounterOpen);
        });

    /// <summary>The open Library takes the wheel and the clicks of its own box alone; a card in it opens the big one.</summary>
    [Fact]
    public void The_open_library_scrolls_and_shows_the_big_card()
    {
        var cards = BgLobbyPanelTests.SeasonCards();
        With(BgHubScenes.Crowded(cards), cards, new AppSettings { BgHubTab = OverlayViewModel.HubLibrary }, 1920, (view, model) =>
        {
            for (var tier = 1; tier <= 7; tier++)
            {
                model.ShowHubTier.Execute(tier);
            }

            Settle(view);
            var list = view.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "LibraryList");
            Assert.True(list.ScrollBarMaximum.Y > 0);
            var spot = list.TranslatePoint(new Point(60, 80), view)!.Value;
            Assert.Equal(MouseZone.Click, view.ZoneAt(spot));
            ((Window)TopLevel.GetTopLevel(view)!).MouseWheel(spot, new Vector(0, -1));
            Settle(view);
            Assert.True(list.Offset.Y > 0);
            Assert.Contains(list.GetVisualDescendants().OfType<Control>(), c => CardPreview.GetCardId(c) is { Length: > 0 });
            Assert.Equal(MouseZone.None, view.ZoneAt(new Point(list.TranslatePoint(default, view)!.Value.X - 40, 700)));
        });
    }

    [Fact]
    public void Panels_round_the_board_fade_while_the_mouse_is_on_the_leaderboard()
    {
        var cards = BgLobbyPanelTests.SeasonCards();
        With(BgHubScenes.Crowded(cards), cards, new AppSettings(), 1920, (view, model) =>
        {
            model.HoverLeaderboard(1);
            Assert.All(new[] { "odds", "bg-counters", "bg-hub" }, id => Assert.Equal(0.3, ((Control)Panel(view, id).Content!).Opacity));
            model.HoverLeaderboard(0);
            Assert.Equal(1, ((Control)Panel(view, "odds").Content!).Opacity);
        });
    }

    private static void With(LiveSnapshot moment, CardDb cards, AppSettings settings, int width, Action<OverlayView, OverlayViewModel> check) => AvaloniaSkia.Run(() =>
    {
        var window = new Window { Width = width, Height = 1080 };
        // Without the fades: a panel that gives way is still in sight while it goes out, where Windows has animations on
        var reduced = Motion.Reduced;
        try
        {
            Motion.Reduced = true;
            var model = new OverlayViewModel();
            var view = new OverlayView { DataContext = model, Settings = settings };
            window.Content = view;
            window.Show();
            view.Fit(width, 1080);
            model.Update(moment, cards, settings, null);
            Settle(view);
            check(view, model);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Motion.Reduced = reduced;
        }
    });

    private static void Settle(OverlayView view)
    {
        for (var pass = 0; pass < 5; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            view.UpdateLayout();
        }

        // The hit test looks at the last frame drawn.
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    }

    private static Point Middle(Control e, Visual root) => e.TranslatePoint(new Point(e.Bounds.Width / 2, e.Bounds.Height / 2), root)!.Value;

    private static Dictionary<string, OverlayPlay.Box> Boxes(OverlayView view) =>
        view.GetVisualDescendants().OfType<MovablePanel>().Where(p => p is { IsEffectivelyVisible: true, Bounds: { Width: > 0, Height: > 0 } }).ToDictionary(p => p.Id, p => BoxOf(p, view));

    private static OverlayPlay.Box BoxOf(Control e, Visual root)
    {
        var at = new Rect(e.Bounds.Size).TransformToAABB(e.TransformToVisual(root)!.Value);
        return new(at.Left, at.Top, at.Right, at.Bottom);
    }

    private static MovablePanel Panel(OverlayView view, string id) => view.GetVisualDescendants().OfType<MovablePanel>().Single(p => p.Id == id);
}
