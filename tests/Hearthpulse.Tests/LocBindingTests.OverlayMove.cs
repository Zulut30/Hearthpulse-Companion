using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.Core.Tracking.Counters;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

public sealed partial class LocBindingTests
{
    /// <summary>
    /// The Avalonia Battlegrounds counters (AC14), with the pointer: the grip drags the panel without Ctrl or unlocking and
    /// saves its place; locked, a chip clicks and a drag from it moves nothing; armed (Ctrl), a press that does not move is
    /// still the chip's click (no shield over the chips), one that moves 4 units drags the panel and the chip does not
    /// click; the tag's buttons still click. The chip clicks to its very edge, and its tooltip says how to move the panel.
    /// </summary>
    [Fact]
    public void Avalonia_counters_move_by_their_grip_and_from_a_chip_only_once_the_press_moves() => Headless.Run(CountersMove);

    private static void CountersMove()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var app = Application.Current!;
        var theme = Theme();
        var window = new Window { Width = 1920, Height = 1080 };
        // The overlay's UI font is Inter, which the app registers at startup and the headless platform does not have.
        window.Resources["UiFont"] = Avalonia.Media.FontFamily.Default;
        // Moves with the left button held, as a real drag sends them: a pending press lets go once the button is up.
        const RawInputModifiers Held = RawInputModifiers.LeftMouseButton;
        try
        {
            var model = new OverlayViewModel();
            var view = new OverlayView { DataContext = model };
            window.Content = view;
            window.Show();
            view.Fit(1920, 1080);
            var counter = new CounterView("bg-test", "Tavern spells", "+3/+3", null, false, null, "Tavern spells cast", ["2 this game"], true);
            var bg = new BattlegroundsView(11, 5, 6, "TB_BaconShop_HERO_72", 5, 2, 6, false, false, false, [], ["BEAST"], true, [], [], [], [], null, 0, [], [])
            {
                Counters = [counter],
            };
            model.Update(LiveSnapshot.Empty with { InGame = true, Battlegrounds = bg }, CardDb.Empty, new AppSettings { ShowTurnTimer = false }, null);
            Settle();
            var panel = view.GetLogicalDescendants().OfType<MovablePanel>().Single(p => p.Id == "bg-counters");
            Assert.True(panel.IsVisible);
            Assert.True(panel.DragsFromContent);
            var grip = Assert.Single(panel.GetVisualDescendants().OfType<Border>(), b => b.Name == "BgCountersGrip");
            Assert.True(MovablePanel.GetMoveHandle(grip));
            Assert.True(OverlayHit.GetInteractive(grip));
            Assert.Equal("Drag to move the counters", ToolTip.GetTip(grip));
            Assert.Equal("Move counters", AutomationProperties.GetName(grip));
            Assert.Single(panel.GetVisualDescendants().OfType<Button>(), b => AutomationProperties.GetName(b) == "Tavern spells");

            // The grip, locked: the panel follows the pointer and its place is saved.
            var start = Center(grip);
            var before = Spot();
            window.MouseDown(start, MouseButton.Left);
            Assert.True(panel.IsDragging);
            window.MouseMove(start + new Point(120, -80), Held);
            window.MouseUp(start + new Point(120, -80), MouseButton.Left);
            Settle();
            Assert.False(panel.IsDragging);
            Assert.InRange(Spot().X - before.X, 108, 132);
            Assert.InRange(before.Y - Spot().Y, 68, 92);
            Assert.True(view.Settings.Panels.ContainsKey("bg-counters"));

            // Locked: the chip clicks (its details open); a drag from it moves nothing.
            var moved = Spot();
            var press = Center(Chip());
            window.MouseDown(press, MouseButton.Left);
            window.MouseMove(press + new Point(10, 0), Held);
            Assert.False(panel.IsDragging);
            window.MouseUp(press + new Point(10, 0), MouseButton.Left);
            Settle();
            Assert.NotNull(model.BgCounterOpen);
            Assert.Equal(moved, Spot());

            // The chip's edge is the chip too: a click 2 units inside its frame closes the details.
            var frame = Frame();
            var edge = frame.TranslatePoint(new Point(2, frame.Bounds.Height / 2), window)!.Value;
            window.MouseDown(edge, MouseButton.Left);
            window.MouseUp(edge, MouseButton.Left);
            Settle();
            Assert.Null(model.BgCounterOpen);
            var tip = Assert.IsType<ContentControl>(ToolTip.GetTip(Frame()));
            var tipWindow = new Window { Content = new ContentControl { Content = Assert.Single(model.BgCounters), ContentTemplate = tip.ContentTemplate } };
            tipWindow.Show();
            Dispatcher.UIThread.RunJobs();
            tipWindow.UpdateLayout();
            var tipText = tipWindow.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            tipWindow.Close();
            // The tip names the counter and says what it counts; no value, no cards, no moving hint (the grip has its own).
            Assert.Equal(["Tavern spells", "Tavern spells cast"], tipText);

            // Armed with Ctrl: a press that does not move is the chip's click (the details open again)...
            Assert.True(view.UpdateDragArm(panel.TranslatePoint(new Point(10, 10), view)!.Value, controlDown: true));
            Settle();
            Assert.True(panel.IsDragArmed);
            press = Center(Chip());
            window.MouseDown(press, MouseButton.Left);
            Assert.False(panel.IsDragging);
            window.MouseUp(press, MouseButton.Left);
            Settle();
            Assert.NotNull(model.BgCounterOpen);

            // ...2 units is still a click in waiting, 4 a drag that takes the press from the chip (the details stay open).
            window.MouseDown(press, MouseButton.Left);
            window.MouseMove(press + new Point(2, 0), Held);
            Assert.False(panel.IsDragging);
            window.MouseMove(press + new Point(60, 0), Held);
            Assert.True(panel.IsDragging);
            window.MouseUp(press + new Point(60, 0), MouseButton.Left);
            Settle();
            Assert.False(panel.IsDragging);
            Assert.NotNull(model.BgCounterOpen);
            Assert.InRange(Spot().X - moved.X, 48, 72);

            // The tag's buttons click rather than drag.
            var larger = Part<Button>(panel, "PART_Larger");
            Assert.True(larger.IsEffectivelyVisible);
            window.MouseDown(Center(larger), MouseButton.Left);
            Assert.False(panel.IsDragging);
            window.MouseUp(Center(larger), MouseButton.Left);
            Settle();
            Assert.Equal(PanelSnap.ScaleText(PanelLayout.StepScale(1, up: true)), panel.ScaleText);

            Point Center(Control control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

            // A click rebuilds the chips (their open state is part of each): the chip as it is now.
            Button Chip() => panel.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Tavern spells");

            Border Frame() => Chip().GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("bgCounterChip"));

            Point Spot() => panel.TranslatePoint(default, view)!.Value;
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }

        // Hit tests read the last rendered frame: render after the layout pass.
        void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        static T Part<T>(Control panel, string name) where T : Control =>
            Assert.Single(panel.GetVisualDescendants().OfType<T>(), c => c.Name == name);
    }

    /// <summary>
    /// The Avalonia overlay during a game: Ctrl over a panel arms it (frame, move hint, corner marker) and the overlay
    /// takes the mouse there; let go, the panel lets clicks through again. Dragging the marker resizes the panel in wheel
    /// steps and saves it; the overlay keeps the mouse for the whole drag, and a drag that lost the pointer or its
    /// release ends.
    /// </summary>
    [Fact]
    public void Avalonia_panel_arms_with_ctrl_resizes_by_its_corner_and_ends_a_drag_that_lost_the_pointer() => Headless.Run(OverlayMoveResize);

    private static void OverlayMoveResize()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var app = Application.Current!;
        var theme = Theme();
        var window = new Window { Width = 1920, Height = 1080 };
        // The overlay's UI font is Inter, which the app registers at startup and the headless platform does not have.
        window.Resources["UiFont"] = Avalonia.Media.FontFamily.Default;
        try
        {
            var model = new OverlayViewModel();
            var view = new OverlayView { DataContext = model };
            var layoutChanges = 0;
            view.LayoutChanged += () => layoutChanges++;
            window.Content = view;
            window.Show();
            view.Fit(1920, 1080);
            // The turn timer has no buttons of its own: outside Ctrl every click over it is the game's.
            var timer = view.GetLogicalDescendants().OfType<MovablePanel>().Single(p => p.Id == "turn-timer");
            timer.Shown = true;
            Settle();
            Assert.True(timer.Bounds.Width > 0);

            Assert.False(view.UpdateDragArm(Inside(), controlDown: false));
            Assert.False(timer.IsDragArmed);
            Assert.False(view.IsInteractiveAt(Inside()));
            Assert.False(view.UpdateDragArm(new Point(5, 5), controlDown: true));

            var bounds = timer.Bounds;
            Arm();
            Assert.True(timer.IsDragArmed);
            // Armed, the panel stays where and as wide as it was: the tag with the hint and buttons, wider than the
            // turn timer, reaches past it without widening it.
            Assert.Equal(bounds, timer.Bounds);
            Assert.True(timer.ArmedArea().Width > bounds.Width + 50, timer.ArmedArea().ToString());
            Assert.True(view.IsInteractiveAt(Inside()));
            Assert.True(Part<Rectangle>(timer, "Frame").IsVisible);
            var hint = Part<TextBlock>(timer, "ArmedHint");
            Assert.True(hint.IsVisible);
            Assert.Equal("Drag to move · corner or wheel to resize · right-click to reset", hint.Text);
            var grip = Part<Border>(timer, "PART_Grip");
            Assert.True(grip.IsVisible);
            var area = timer.ArmedArea();
            Assert.True(area.Right > timer.Bounds.Width + 3 && area.Bottom > timer.Bounds.Height + 3, area.ToString());

            // The marker is one size and sticks out of the corner as far at every panel size, as in the WPF overlay.
            foreach (var scale in new[] { 0.6, 1.6 })
            {
                timer.Apply(new PanelPlacement { X = 0.3, Y = 0.1, Scale = scale }, new Size(1920, 1080));
                Settle();
                var marker = new Rect(grip.TranslatePoint(default, view)!.Value, grip.TranslatePoint(new Point(grip.Bounds.Width, grip.Bounds.Height), view)!.Value);
                var panel = new Rect(timer.TranslatePoint(default, view)!.Value, timer.TranslatePoint(new Point(timer.Bounds.Width, timer.Bounds.Height), view)!.Value);
                Assert.Equal(14, marker.Width, 1);
                Assert.Equal(14, marker.Height, 1);
                Assert.Equal(6, marker.Right - panel.Right, 1);
                Assert.Equal(6, marker.Bottom - panel.Bottom, 1);
            }

            timer.Apply(null, new Size(1920, 1080));
            Settle();

            // Ctrl let go: no frame, no marker, clicks go to the game.
            Assert.False(view.UpdateDragArm(Inside(), controlDown: false));
            Settle();
            Assert.False(timer.IsDragArmed);
            Assert.False(grip.IsVisible);
            Assert.False(view.IsInteractiveAt(Inside()));

            // Drag the corner a fifth of the way out along the diagonal: 120 %, saved like a wheel step, the top-left
            // corner where it was.
            Arm();
            var origin = timer.TranslatePoint(default, view);
            var size = timer.Bounds.Size;
            var corner = timer.TranslatePoint(new Point(size.Width - 3, size.Height - 3), window)!.Value;
            window.MouseDown(corner, MouseButton.Left);
            Assert.True(timer.IsDragging);
            // Ctrl let go and the pointer off the panel and the game: the overlay keeps the mouse until the button is up.
            Assert.True(view.UpdateDragArm(null, controlDown: false));
            Assert.True(timer.IsDragArmed);
            window.MouseMove(corner + new Point(size.Width * 0.2, size.Height * 0.2));
            Settle();
            Assert.Equal(PanelSnap.ScaleText(1.2), timer.ScaleText);
            window.MouseUp(corner + new Point(size.Width * 0.2, size.Height * 0.2), MouseButton.Left);
            Settle();
            Assert.False(timer.IsDragging);
            Assert.Equal(1.2, view.Settings.Panels["turn-timer"].Scale, 3);
            Assert.Equal(origin, timer.TranslatePoint(default, view));
            Assert.Equal(1, layoutChanges);
            Assert.False(view.UpdateDragArm(null, controlDown: false));
            Assert.False(timer.IsDragArmed);

            // A drag that loses the pointer (the player switched windows) ends where the panel is and is saved.
            Arm();
            var body = timer.TranslatePoint(new Point(10, 10), window)!.Value;
            window.MouseDown(body, MouseButton.Left);
            Assert.True(timer.IsDragging);
            timer.RaiseEvent(new PointerCaptureLostEventArgs(timer, new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true)));
            Assert.False(timer.IsDragging);
            Assert.Equal(2, layoutChanges);
            Assert.False(view.UpdateDragArm(null, controlDown: false));
            Assert.False(timer.IsDragArmed);
            window.MouseUp(body, MouseButton.Left);

            // A drag whose release never reached the panel: once the host reads both buttons up during a game, it ends,
            // so the overlay does not keep the mouse over the whole game. Not while a button is down, nor in layout mode.
            Arm();
            body = timer.TranslatePoint(new Point(10, 10), window)!.Value;
            window.MouseDown(body, MouseButton.Left);
            Assert.True(timer.IsDragging);
            view.EndReleasedDrags((true, false));
            view.EndReleasedDrags((false, true));
            Assert.True(timer.IsDragging);
            model.LayoutEditing = true;
            view.EndReleasedDrags((false, false));
            Assert.True(timer.IsDragging);
            model.LayoutEditing = false;
            view.EndReleasedDrags((false, false));
            Assert.False(timer.IsDragging);
            Assert.Equal(3, layoutChanges);
            Assert.False(view.UpdateDragArm(null, controlDown: false));
            Assert.False(timer.IsDragArmed);
            window.MouseUp(body, MouseButton.Left);
            Assert.Equal(3, layoutChanges);

            // The one-time tip: shown and saved the first time the overlay appears over the game, never again; its own
            // card at the top centre, clear of the hand, never taking the pointer.
            var tip = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "MoveTip");
            Assert.False(tip.IsVisible);
            view.OfferMoveTip();
            Settle();
            Assert.True(model.ShowMoveTip);
            Assert.False(model.ShowToast);
            Assert.True(tip.IsEffectivelyVisible);
            Assert.True(tip.TranslatePoint(default, view)!.Value.Y < 40);
            Assert.False(tip.IsHitTestVisible);
            Assert.Contains("Hold Ctrl over a panel to move or resize it", tip.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
            Assert.True(view.Settings.OverlayMoveTipShown);
            Assert.Equal(4, layoutChanges);
            view.OfferMoveTip();
            Assert.Equal(4, layoutChanges);

            // Layout mode: the marker on every shown panel, none on the placeholders.
            model.LayoutEditing = true;
            Settle();
            Assert.True(grip.IsVisible);
            var placeholder = view.GetLogicalDescendants().OfType<MovablePanel>().Single(p => p.Id == "opponent");
            Assert.False(Part<Border>(placeholder, "PART_Grip").IsVisible);

            // A point just inside the panel's top-left corner, where it is now (the content's width can change).
            Point Inside() => timer.TranslatePoint(new Point(10, 10), view)!.Value;

            void Arm()
            {
                Assert.True(view.UpdateDragArm(Inside(), controlDown: true));
                Settle();
            }
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }

        // Hit tests read the last rendered frame: render after the layout pass.
        void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        static T Part<T>(Control panel, string name) where T : Control =>
            Assert.Single(panel.GetVisualDescendants().OfType<T>(), c => c.Name == name);
    }
}
