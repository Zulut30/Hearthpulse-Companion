using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.Core.Tracking.Counters;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// Panels move and resize during a game while Ctrl is held over them: the corner marker's size steps, the one-time tip
/// in both view-model flavours, the WPF panel template (marker, hint, a drag that loses the mouse), and the Battlegrounds
/// counters, which move by their grip and from a chip only once the press moves.
/// </summary>
public sealed class OverlayMoveResizeTests
{
    [Fact]
    public void A_press_drags_by_the_panels_rules_in_both_flavours()
    {
        foreach (var press in new Func<bool, bool, bool, bool, bool, bool, string>[]
                 {
                     (b, t, h, c, a, d) => Hearthpulse.App.Overlay.PanelArming.Press(b, t, h, c, a, d).ToString(),
                     (b, t, h, c, a, d) => Hearthpulse.UI.Overlay.PanelArming.Press(b, t, h, c, a, d).ToString(),
                 })
        {
            // (button, tag, handle, corner, armed, drags from content)
            Assert.Equal("None", press(true, true, false, false, true, true));       // the tag's buttons click
            Assert.Equal("Drag", press(false, false, true, false, false, true));     // the grip needs no Ctrl
            Assert.Equal("None", press(true, false, false, false, false, true));     // locked: the chip clicks
            Assert.Equal("Pending", press(true, false, false, false, true, true));   // armed: a click unless it moves
            Assert.Equal("Drag", press(false, false, false, true, true, true));      // the corner marker resizes at once
            Assert.Equal("None", press(true, false, false, false, true, false));     // other panels' buttons click
            Assert.Equal("Drag", press(false, false, false, false, true, false));
            Assert.Equal("None", press(false, false, false, false, false, false));
        }

        Assert.False(Hearthpulse.App.Overlay.PanelArming.Dragged(2, 3));
        Assert.True(Hearthpulse.App.Overlay.PanelArming.Dragged(4, 0));
        Assert.True(Hearthpulse.UI.Overlay.PanelArming.Dragged(-3, -3));
    }

    /// <summary>
    /// The WPF Battlegrounds counters (AC14): the grip drags the panel without Ctrl or unlocking and saves its place;
    /// locked, a press on a chip is the chip's; armed, the chip's press waits and becomes a drag once it moves 4 units (no
    /// shield over the chips, so a press that does not move reaches the chip); the tag's buttons still click. The chip is a
    /// button that clicks on release, so the drag can take the press back. With no window the presses read the mouse at
    /// (0, 0), so the moves go straight to <see cref="MovablePanel.DragTo"/>. A raised press cannot make the button
    /// pressed (WPF reads the button's state from the real mouse), so the click is checked by its route: a press that does
    /// not move leaves the press and the release to the chip, whose click opens the details; after a drag the panel takes
    /// the release and the chip's never comes.
    /// </summary>
    [Fact]
    public void Wpf_counters_move_by_their_grip_and_from_a_chip_only_once_the_press_moves() => WpfThread.Run(WpfCounters);

    private static void WpfCounters()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve("Tavern", 0, 0, 1)));
        var model = new WpfOverlay();
        var settings = new AppSettings { ShowTurnTimer = false };
        var window = new OverlayWindow(model, settings);
        var root = (FrameworkElement)window.Content;
        var counter = new CounterView("bg-test", "Tavern spells", "+3/+3", null, false, null, "Tavern spells cast", ["2 this game"], true);
        var bg = new BattlegroundsView(11, 5, 6, "TB_BaconShop_HERO_72", 5, 2, 6, false, false, false, [], ["BEAST"], true, [], [], [], [], null, 0, [], [])
        {
            Counters = [counter],
        };
        model.Update(LiveSnapshot.Empty with { InGame = true, Battlegrounds = bg }, CardDb.Empty, settings, null);
        root.Measure(new Size(1920, 1080));
        root.Arrange(new Rect(0, 0, 1920, 1080));
        Idle();
        root.UpdateLayout();
        var panel = Descendants<MovablePanel>(root).Single(p => p.Id == "bg-counters");
        Assert.True(panel.Shown);
        Assert.True(panel.DragsFromContent);
        var grip = (Border)window.FindName("BgCountersGrip");
        Assert.True(MovablePanel.GetMoveHandle(grip));
        Assert.True(OverlayHit.GetInteractive(grip));
        Assert.Equal(Cursors.SizeAll, grip.Cursor);
        Assert.Equal("Drag to move the counters", grip.ToolTip);
        Assert.Equal("Move counters", AutomationProperties.GetName(grip));
        var (chip, title) = Chip();
        // The button fills the chip to its frame (its edges click too), and the chip's tooltip says how to move the panel.
        var frame = (Border)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(chip));
        Assert.Equal("Chip", frame.Name);
        Assert.Equal(new Thickness(0), frame.Padding);
        Assert.Equal(frame.ActualWidth - 2, chip.ActualWidth, 1);
        Assert.Equal(frame.ActualHeight - 2, chip.ActualHeight, 1);
        var tip = (ToolTip)frame.ToolTip;
        Assert.Contains("To move the counters, drag the grip on the left, or hold Ctrl and drag a counter", LogicalText((DependencyObject)tip.ContentTemplate.LoadContent()));
        Assert.Equal(ClickMode.Release, chip.ClickMode);
        Assert.Same(model.ToggleBgCounter, chip.Command);
        Assert.Equal("bg-test", chip.CommandParameter);
        PanelPlacement? saved = null;
        panel.PlacementChanged += (_, placement) => saved = placement;

        // The grip, locked: a drag at once, saved where it ends.
        Assert.True(Press(Descendants<TextBlock>(grip).Single()).Handled);
        Assert.True(panel.IsDragging);
        panel.DragTo(new Point(300, -200));
        Release(panel);
        Assert.False(panel.IsDragging);
        Assert.NotNull(saved);

        // Locked: the chip's press is the chip's, and no move makes it a drag.
        saved = null;
        Assert.False(Press(title).Handled);
        panel.DragTo(new Point(40, 0));
        Assert.False(panel.IsDragging);
        Release(panel);
        Assert.Null(saved);

        // Armed: no shield over the chips; a press that does not move is the chip's click.
        panel.IsDragArmed = true;
        root.UpdateLayout();
        Assert.Equal(Visibility.Collapsed, Part(panel, "Shield").Visibility);
        Assert.False(Press(title).Handled);
        panel.DragTo(new Point(2, 1));
        Assert.False(Release(panel).Handled);
        Assert.False(panel.IsDragging);
        Assert.Null(saved);
        Click(chip);
        Assert.Equal("bg-test", model.BgCounterOpen?.Id);
        // The click rebuilt the chips: the row holds a new one.
        root.UpdateLayout();
        (chip, title) = Chip();
        Click(chip);
        Assert.Null(model.BgCounterOpen);
        root.UpdateLayout();
        (chip, title) = Chip();

        // Armed, 2 units is still a click, 4 a drag: the panel takes the release, so the chip does not click.
        Assert.False(Press(title).Handled);
        panel.DragTo(new Point(2, 1));
        Assert.False(panel.IsDragging);
        panel.DragTo(new Point(10, 0));
        Assert.True(panel.IsDragging);
        Assert.True(Release(panel).Handled);
        Assert.False(panel.IsDragging);
        Assert.NotNull(saved);
        Assert.Null(model.BgCounterOpen);

        // Armed, the tag's buttons click rather than drag.
        Assert.False(Press(Part(panel, "PART_Larger")).Handled);
        Assert.False(panel.IsDragging);
        window.Close();

        static FrameworkElement Part(MovablePanel panel, string name) => (FrameworkElement)panel.Template.FindName(name, panel);

        (Button Chip, TextBlock Title) Chip()
        {
            var button = Descendants<Button>(panel).Single(b => AutomationProperties.GetName(b) == "Tavern spells");
            return (button, Descendants<TextBlock>(button).First(t => t.Text == "Tavern spells"));
        }
    }

    /// <summary>
    /// A left press as the mouse gives it: PreviewMouseDown tunnels to <paramref name="source"/>, each element on the way
    /// raising its own PreviewMouseLeftButtonDown with it as the original source.
    /// </summary>
    private static MouseButtonEventArgs Press(UIElement source)
    {
        var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent };
        source.RaiseEvent(press);
        return press;
    }

    private static MouseButtonEventArgs Release(UIElement panel)
    {
        var release = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent };
        panel.RaiseEvent(release);
        return release;
    }

    /// <summary>
    /// The button's click, as its release over it gives it: through its automation peer (no real mouse here), which queues
    /// the click on the dispatcher.
    /// </summary>
    private static void Click(Button button)
    {
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke)).Invoke();
        Idle();
    }

    private delegate double CornerScale(double scale, double width, double height, double dx, double dy);

    [Fact]
    public void Corner_drag_resizes_along_the_diagonal_in_wheel_steps_within_the_limits()
    {
        foreach (var corner in new CornerScale[] { Hearthpulse.App.Overlay.PanelSnap.CornerScale, Hearthpulse.UI.Overlay.PanelSnap.CornerScale })
        {
            Assert.Equal(1, corner(1, 200, 100, 0, 0));
            Assert.Equal(1.2, corner(1, 200, 100, 40, 20), 3);      // the corner moved a fifth of the way along the diagonal
            Assert.Equal(1.15, corner(1, 200, 100, 40, 0), 3);      // sideways only: 1.16, to the 5 % step
            Assert.Equal(1.15, corner(1.3, 260, 130, -26, -13), 3); // smaller from 130 %: 1.17, to the step
            Assert.Equal(0.6, corner(1, 200, 100, -500, -500));     // never below the wheel's limits
            Assert.Equal(1.6, corner(1, 200, 100, 900, 900));
            Assert.Equal(1.3, corner(1.3, 0, 0, 40, 20));           // nothing laid out yet: unchanged
        }
    }

    [Fact]
    public void The_move_tip_shows_once_over_the_game_away_from_the_toast_and_waits_out_layout_mode()
    {
        foreach (var make in new Func<(Func<AppSettings, bool> Offer, Func<(bool Tip, bool Toast)> Shown, Action<bool> Layout)>[]
                 {
                     () => { var vm = new WpfOverlay(); return (vm.OfferMoveTip, () => (vm.ShowMoveTip, vm.ShowToast), v => vm.LayoutEditing = v); },
                     () => { var vm = new AvaOverlay(); return (vm.OfferMoveTip, () => (vm.ShowMoveTip, vm.ShowToast), v => vm.LayoutEditing = v); },
                 })
        {
            var settings = new AppSettings();
            var first = make();
            first.Layout(true);
            Assert.False(first.Offer(settings));
            Assert.False(settings.OverlayMoveTipShown);
            Assert.Equal((false, false), first.Shown());

            // Its own spot at the top centre (ShowMoveTip), not the end-of-game toast over the hand.
            first.Layout(false);
            Assert.True(first.Offer(settings));
            Assert.True(settings.OverlayMoveTipShown);
            Assert.Equal((true, false), first.Shown());

            // The flag is in the settings: a new overlay (theme change, next start) does not show it again.
            var next = make();
            Assert.False(next.Offer(settings));
            Assert.Equal((false, false), next.Shown());
        }

        Assert.True(AppSettings.FromJson(new AppSettings { OverlayMoveTipShown = true }.ToJson()).OverlayMoveTipShown);
        Assert.False(AppSettings.FromJson("{}").OverlayMoveTipShown);
    }

    [Fact]
    public void Wpf_panel_shows_its_corner_marker_and_move_hint_and_ends_a_drag_that_lost_the_mouse() => WpfThread.Run(WpfPanel);

    /// <summary>
    /// The WPF panel tag at the screen's edges (AC8), as in the Avalonia overlay: the Battlegrounds tab strip at its
    /// default spot, flush with the top at the right edge, armed, shows its whole tag under itself, its row 8 below it, lined up with its
    /// right side with the lock in the corner; in the middle of the screen the tag is above it at its left edge again.
    /// </summary>
    [Fact]
    public void Wpf_panel_tag_goes_under_a_panel_at_the_top_and_lines_up_right_at_the_right_edge() => WpfThread.Run(WpfPanelTag);

    private static void WpfPanelTag()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve("Tavern", 0, 0, 1)));
        var window = new OverlayWindow(new WpfOverlay(), new AppSettings());
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(1920, 1080));
        root.Arrange(new Rect(0, 0, 1920, 1080));
        Idle();
        root.UpdateLayout();
        var session = Descendants<MovablePanel>(root).Single(p => p.Id == "bg-hub");
        var surface = (FrameworkElement)session.Parent;
        session.Shown = true;
        session.IsDragArmed = true;
        Settle();
        var chrome = Part("PART_Chrome");
        var row = (Panel)Part("PART_TagRow");
        Assert.Equal(Visibility.Visible, chrome.Visibility);
        var tag = Bounds(chrome);
        var panel = Bounds(session);
        Assert.True(tag.Top >= panel.Bottom, $"{tag} {panel}");
        // Within a unit: layout rounding snaps to the test machine's pixels.
        Assert.InRange(Bounds(row).Top - panel.Bottom, 7, 9);
        Assert.True(tag.Left >= 0 && tag.Right <= 1920 && tag.Bottom <= 1080, tag.ToString());
        Assert.InRange(tag.Right - panel.Right, 3, 5);
        Assert.Equal("PART_Lock", ((FrameworkElement)row.Children[^1]).Name);

        session.Apply(new PanelPlacement { X = 0.4, Y = 0.5, Scale = 1 }, new Size(1920, 1080));
        Settle();
        tag = Bounds(chrome);
        panel = Bounds(session);
        Assert.InRange(panel.Top - tag.Top, PanelLayout.TagHeight - 1, PanelLayout.TagHeight + 1);
        Assert.InRange(panel.Left - tag.Left, PanelLayout.TagInset - 1, PanelLayout.TagInset + 1);
        Assert.Equal("PART_Lock", ((FrameworkElement)row.Children[0]).Name);

        FrameworkElement Part(string name) => (FrameworkElement)session.Template.FindName(name, session);

        Rect Bounds(FrameworkElement element) => element.TransformToAncestor(surface).TransformBounds(new Rect(element.RenderSize));

        // The tag is placed after a layout pass, which lays it out again.
        void Settle()
        {
            root.UpdateLayout();
            Idle();
            root.UpdateLayout();
        }
    }

    private static void WpfPanel()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve("Tavern", 0, 0, 1)));
        var model = new WpfOverlay();
        var window = new OverlayWindow(model, new AppSettings());
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(1920, 1080));
        root.Arrange(new Rect(0, 0, 1920, 1080));
        Idle();
        root.UpdateLayout();
        var panels = Descendants<MovablePanel>(root).ToDictionary(p => p.Id);
        var deck = panels["deck"];
        deck.Shown = true;
        root.UpdateLayout();
        FrameworkElement Part(MovablePanel panel, string name) => (FrameworkElement)panel.Template.FindName(name, panel);

        // A shown panel during a game: no marker until Ctrl arms it.
        Assert.Equal(Visibility.Collapsed, Part(deck, "PART_Grip").Visibility);
        var width = deck.ActualWidth;
        var spot = deck.TranslatePoint(default, (FrameworkElement)deck.Parent);
        deck.IsDragArmed = true;
        root.UpdateLayout();
        // Armed, the panel stays where and as wide as it was: the tag with the hint and buttons, wider than the deck,
        // reaches past it without widening it (it widened the deck by about 190 units and moved it left).
        Assert.Equal(width, deck.ActualWidth, 1);
        Assert.Equal(spot, deck.TranslatePoint(default, (FrameworkElement)deck.Parent));
        Assert.True(deck.ArmedArea().Width > width + 50, deck.ArmedArea().ToString());
        Assert.Equal(Visibility.Visible, Part(deck, "PART_Grip").Visibility);
        Assert.Equal(Visibility.Visible, Part(deck, "Frame").Visibility);
        var hint = (TextBlock)Part(deck, "ArmedHint");
        Assert.Equal(Visibility.Visible, hint.Visibility);
        Assert.Equal("Drag to move · corner or wheel to resize · right-click to reset", hint.Text);
        // The marker sits just outside the corner: the mouse over it keeps the panel armed.
        var area = deck.ArmedArea();
        Assert.True(area.Right > deck.ActualWidth + 3 && area.Bottom > deck.ActualHeight + 3, area.ToString());

        // The marker is one size and sticks out of the corner as far at every panel size, as in the Avalonia overlay.
        var surface = (FrameworkElement)deck.Parent;
        foreach (var scale in new[] { 0.6, 1.6 })
        {
            deck.Apply(new PanelPlacement { X = 0.3, Y = 0.1, Scale = scale }, new Size(1920, 1080));
            root.UpdateLayout();
            var grip = Part(deck, "PART_Grip");
            var marker = grip.TransformToAncestor(surface).TransformBounds(new Rect(grip.RenderSize));
            var panel = deck.TransformToAncestor(surface).TransformBounds(new Rect(deck.RenderSize));
            // To whole units: layout rounding snaps to the test machine's pixels.
            Assert.Equal(14, marker.Width, 0);
            Assert.Equal(14, marker.Height, 0);
            Assert.Equal(6, marker.Right - panel.Right, 0);
            Assert.Equal(6, marker.Bottom - panel.Bottom, 0);
        }

        deck.Apply(null, new Size(1920, 1080));
        root.UpdateLayout();

        // The marker pressed on its icon resizes: a fifth of the way out along the diagonal makes 120 %, the top-left
        // corner stays, and the size is saved like a wheel step. With no window the press reads the mouse at (0, 0)
        // (no presentation source), so the step goes straight to DragTo.
        PanelPlacement? saved = null;
        deck.PlacementChanged += (_, placement) => saved = placement;
        var before = deck.TranslatePoint(default, surface);
        var icon = Descendants<TextBlock>(Part(deck, "PART_Grip")).Single();
        // As a real click: PreviewMouseDown tunnels down to the icon, and each element on the way raises its own
        // PreviewMouseLeftButtonDown (a direct event) with the icon as the original source.
        icon.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent });
        Assert.True(deck.IsDragging);
        Assert.True(deck.IsResizing);
        deck.DragTo(new Point(deck.ActualWidth * 0.2, deck.ActualHeight * 0.2));
        root.UpdateLayout();
        Assert.Equal(PanelSnap.ScaleText(1.2), deck.ScaleText);
        var after = deck.TranslatePoint(default, surface);
        Assert.Equal(before.X, after.X, 0);
        Assert.Equal(before.Y, after.Y, 0);
        deck.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent });
        Assert.False(deck.IsDragging);
        Assert.Equal(1.2, saved!.Scale, 3);
        Assert.Equal(before.X / surface.ActualWidth, saved.X, 3);
        Assert.Equal(before.Y / surface.ActualHeight, saved.Y, 3);
        deck.Apply(null, new Size(1920, 1080));
        root.UpdateLayout();
        saved = null;

        // A drag that loses the mouse (the panel hid, the player switched windows) ends and saves where the panel is.
        deck.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
        Assert.True(deck.IsDragging);
        Assert.False(deck.IsResizing);
        deck.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.LostMouseCaptureEvent });
        Assert.False(deck.IsDragging);
        Assert.NotNull(saved);
        Assert.Equal(1, saved!.Scale);

        // Released Ctrl: back to letting clicks through, no marker.
        deck.IsDragArmed = false;
        Assert.False(OverlayHit.GetInteractive(deck));
        Assert.Equal(Visibility.Collapsed, Part(deck, "PART_Grip").Visibility);

        // The one-time tip: its own card at the top centre, clear of the hand, never taking the mouse.
        var tip = (FrameworkElement)window.FindName("MoveTip");
        Assert.NotEqual(Visibility.Visible, tip.Visibility);
        Assert.True(model.OfferMoveTip(new AppSettings()));
        root.UpdateLayout();
        Assert.Equal(Visibility.Visible, tip.Visibility);
        Assert.Equal((HorizontalAlignment.Center, VerticalAlignment.Top), (tip.HorizontalAlignment, tip.VerticalAlignment));
        Assert.True(tip.TranslatePoint(default, surface).Y < 40);
        Assert.False(tip.IsHitTestVisible);
        Assert.Contains("Hold Ctrl over a panel to move or resize it", Descendants<TextBlock>(tip).Select(t => t.Text));
        Assert.False(model.ShowToast);

        // Layout mode: the marker on every shown panel, none on the placeholders.
        model.LayoutEditing = true;
        root.UpdateLayout();
        Assert.Equal(Visibility.Visible, Part(deck, "PART_Grip").Visibility);
        Assert.Equal(Visibility.Collapsed, Part(panels["opponent"], "PART_Grip").Visibility);
        window.Close();
    }

    private static void Idle()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    /// <summary>The texts of the text blocks in a tree not yet laid out (a template's content), by its logical tree.</summary>
    private static IEnumerable<string> LogicalText(DependencyObject root) =>
        LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(child => child is TextBlock text ? [text.Text] : LogicalText(child));

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found)
            {
                yield return found;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }
}
