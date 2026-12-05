using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using AvaArt = Hearthpulse.UI.Infrastructure.CardArt;
using AvaBorder = Avalonia.Controls.Border;
using AvaCanvas = Avalonia.Controls.Canvas;
using AvaControl = Avalonia.Controls.Control;
using AvaDispatcher = Avalonia.Threading.Dispatcher;
using AvaGrid = Avalonia.Controls.Grid;
using AvaHost = Hearthpulse.UI.Controls.CardPreviewHost;
using AvaLayout = Hearthpulse.UI.Controls.CardPreviewLayout;
using AvaPreview = Hearthpulse.UI.Controls.CardPreview;
using AvaRect = Hearthpulse.UI.Controls.PreviewRect;
using AvaStackPanel = Avalonia.Controls.StackPanel;
using AvaTimer = Avalonia.Threading.DispatcherTimer;
using AvaWindow = Avalonia.Controls.Window;
using WpfArt = Hearthpulse.App.Infrastructure.CardArt;
using WpfHost = Hearthpulse.App.Controls.CardPreviewHost;
using WpfLayout = Hearthpulse.App.Controls.CardPreviewLayout;
using WpfPreview = Hearthpulse.App.Controls.CardPreview;
using WpfRect = Hearthpulse.App.Controls.PreviewRect;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// AC10 of TASK-2026-12-05-bg-board-tokens: the full card rises out of a <c>CardPreview.Rise</c> element (scale 0.86,
/// shifted toward it by 0.2 / 0.22 of the distance, clamped to ±28 / ±32, transparent) to its place; on a move to the
/// next element the old card leaves toward its own element on a second layer while the new one rises, never more than
/// two cards; with motion off the card changes at once; a preview without the flag behaves as before. Both UIs.
/// </summary>
[Collection(MotionCollection.Name)]
public sealed class CardPreviewRiseTests
{
    /// <summary>A 4x4 PNG, the art every test card gets on disk.</summary>
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAK0lEQVR4nBXIMQEAMAzDsAArMJ8FFX6be+hRkn0jVCVjCHUuMITKRQ2h6gM5yCMxNa2/WQAAAABJRU5ErkJggg==";

    [Theory]
    // Anchor centre (100, 500), preview centre (440, 312): -68 and 41.36, both clamped.
    [InlineData(80, 480, 40, 40, 300, 100, 280, 424, -28, 32)]
    // Anchor centre (20, 20), preview centre (40, 10): the shares of the distance.
    [InlineData(0, 0, 40, 40, 30, -10, 20, 40, -4, 2.2)]
    // Same centre: no shift.
    [InlineData(100, 100, 50, 50, 75, 75, 100, 100, 0, 0)]
    // Anchor centre (920, 20), preview centre (240, 612): 136 and -130.24, both clamped the other way.
    [InlineData(900, 0, 40, 40, 100, 400, 280, 424, 28, -32)]
    // Anchor centre (20, 300), preview centre (200, 300): only X clamped.
    [InlineData(0, 280, 40, 40, 60, 88, 280, 424, -28, 0)]
    public void Rise_starts_toward_the_anchor_by_shares_of_the_distance_clamped_at_scale_086(
        double ax, double ay, double aw, double ah, double px, double py, double pw, double ph, double shiftX, double shiftY)
    {
        var (x, y, scale) = WpfLayout.RiseFrom(new WpfRect(ax, ay, aw, ah), new WpfRect(px, py, pw, ph));
        Assert.Equal(shiftX, x, 9);
        Assert.Equal(shiftY, y, 9);
        Assert.Equal(0.86, scale);
        Assert.Equal((x, y, scale), AvaLayout.RiseFrom(new AvaRect(ax, ay, aw, ah), new AvaRect(px, py, pw, ph)));
    }

    [Fact]
    public void Wpf_card_rises_and_the_old_one_leaves_toward_its_own_element() => WpfThread.RunFresh(() =>
    {
        var saved = WpfArt.Animate;
        WpfArt.Animate = static () => true;
        var (window, host, tokens) = WpfStage(rise: true);
        try
        {
            var frame = (FrameworkElement)host.Children[0];
            var leaving = (FrameworkElement)host.Children[2];

            // The first token: the card rises from RiseFrom(token, card), the preview itself does not fade.
            host.Show(tokens[0]);
            Assert.Equal(WpfLayout.RiseFrom(Bounds(tokens[0], host), Box(frame)), host.RiseStart);
            Assert.True(frame.HasAnimatedProperties);
            Assert.False(host.HasAnimatedProperties);
            Assert.Null(host.CardLeaving);

            // The next token: the first card leaves toward its token under the new one, both on screen.
            var first = host.CardShown;
            host.Show(tokens[1]);
            Assert.NotNull(first);
            Assert.Same(first, host.CardLeaving);
            Assert.NotNull(host.CardShown);
            Assert.NotSame(first, host.CardShown);
            Assert.Equal(WpfLayout.RiseFrom(Bounds(tokens[0], host), Box(leaving)), host.LeaveEnd);
            Assert.True(leaving.HasAnimatedProperties);
            Assert.True(frame.HasAnimatedProperties);
            Assert.Equal(-1, Panel.GetZIndex(leaving));

            // A third token mid-leave: the leaving card goes at once, the second leaves, the third rises.
            var second = host.CardShown;
            host.Show(tokens[2]);
            Assert.Same(second, host.CardLeaving);
            Assert.Equal(WpfLayout.RiseFrom(Bounds(tokens[2], host), Box(frame)), host.RiseStart);

            // Both motions end: the leaving layer is gone, the card whole in its place.
            WpfUntil(() => host.CardLeaving is null && !frame.HasAnimatedProperties);
            Assert.Equal(Visibility.Collapsed, leaving.Visibility);
            Assert.Equal(1, frame.Opacity);
            Assert.Equal(Matrix.Identity, frame.RenderTransform.Value);

            // The pointer leaves for good: the card leaves toward its token as on a move, the frame is gone.
            var third = host.CardShown;
            ImageSource? leavingAtHide = null;
            var visibility = DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(FrameworkElement));
            void Hidden(object? sender, EventArgs e) => leavingAtHide ??= host.CardLeaving;
            visibility.AddValueChanged(frame, Hidden);
            try
            {
                host.HideSoon(tokens[2]);
                WpfUntil(() => host.CardShown is null);
            }
            finally
            {
                visibility.RemoveValueChanged(frame, Hidden);
            }

            Assert.Same(third, leavingAtHide);
            WpfUntil(() => host.CardLeaving is null);
            Assert.Equal(Matrix.Identity, frame.RenderTransform.Value);
        }
        finally
        {
            window.Close();
            WpfArt.Animate = saved;
        }
    });

    [Fact]
    public void Wpf_with_motion_off_the_card_changes_at_once_and_without_rise_the_preview_is_as_before() => WpfThread.RunFresh(() =>
    {
        var saved = WpfArt.Animate;
        try
        {
            WpfArt.Animate = static () => false;
            var (window, host, tokens) = WpfStage(rise: true);
            try
            {
                var frame = (FrameworkElement)host.Children[0];
                host.Show(tokens[0]);
                var first = host.CardShown;
                host.Show(tokens[1]);
                Assert.NotSame(first, host.CardShown);
                Assert.Null(host.RiseStart);
                Assert.Null(host.CardLeaving);
                Assert.False(frame.HasAnimatedProperties);
                Assert.False(host.HasAnimatedProperties);
                Assert.Equal(Matrix.Identity, frame.RenderTransform.Value);
            }
            finally
            {
                window.Close();
            }

            WpfArt.Animate = static () => true;
            (window, host, tokens) = WpfStage(rise: false);
            try
            {
                var frame = (FrameworkElement)host.Children[0];
                host.Show(tokens[0]);
                Assert.True(host.HasAnimatedProperties);
                host.Show(tokens[1]);
                Assert.Null(host.RiseStart);
                Assert.Null(host.CardLeaving);
                Assert.False(host.HasAnimatedProperties);
                Assert.False(frame.HasAnimatedProperties);
                Assert.Equal(Matrix.Identity, frame.RenderTransform.Value);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            WpfArt.Animate = saved;
        }
    });

    [Fact]
    public void Avalonia_card_rises_and_the_old_one_leaves_toward_its_own_control() => AvaloniaSkia.Run(() =>
    {
        var saved = AvaArt.Animate;
        AvaArt.Animate = static () => true;
        var (window, host, tokens) = AvaStage(rise: true);
        try
        {
            var frame = (AvaControl)host.Children[0];
            var leaving = (AvaControl)host.Children[2];

            host.Show(tokens[0]);
            Assert.Equal(AvaLayout.RiseFrom(Bounds(tokens[0], host), Box(frame)), host.RiseStart);
            Assert.True(host.Rising);
            Assert.False(host.Fading);
            Assert.Null(host.CardLeaving);

            var first = host.CardShown;
            host.Show(tokens[1]);
            Assert.NotNull(first);
            Assert.Same(first, host.CardLeaving);
            Assert.NotNull(host.CardShown);
            Assert.NotSame(first, host.CardShown);
            Assert.Equal(AvaLayout.RiseFrom(Bounds(tokens[0], host), Box(leaving)), host.LeaveEnd);
            Assert.True(host.Rising);
            Assert.Equal(-1, leaving.ZIndex);

            var second = host.CardShown;
            host.Show(tokens[2]);
            Assert.Same(second, host.CardLeaving);

            AvaUntil(() => host.CardLeaving is null && !host.Rising);
            Assert.False(leaving.IsVisible);
            Assert.Equal(1, frame.Opacity);
            Assert.Equal(Avalonia.Matrix.Identity, frame.RenderTransform!.Value);

            var third = host.CardShown;
            host.HideSoon(tokens[2]);
            AvaUntil(() => host.CardShown is null);
            Assert.True(host.CardLeaving is null || ReferenceEquals(third, host.CardLeaving));
            AvaUntil(() => host.CardLeaving is null);
        }
        finally
        {
            window.Close();
            AvaArt.Animate = saved;
        }
    });

    [Fact]
    public void Avalonia_with_motion_off_the_card_changes_at_once_and_without_rise_the_preview_is_as_before() => AvaloniaSkia.Run(() =>
    {
        var saved = AvaArt.Animate;
        try
        {
            AvaArt.Animate = static () => false;
            var (window, host, tokens) = AvaStage(rise: true);
            try
            {
                var frame = (AvaControl)host.Children[0];
                host.Show(tokens[0]);
                var first = host.CardShown;
                host.Show(tokens[1]);
                Assert.NotSame(first, host.CardShown);
                Assert.Null(host.RiseStart);
                Assert.Null(host.CardLeaving);
                Assert.False(host.Rising);
                Assert.False(host.Fading);
                Assert.Equal(Avalonia.Matrix.Identity, frame.RenderTransform!.Value);
            }
            finally
            {
                window.Close();
            }

            AvaArt.Animate = static () => true;
            (window, host, tokens) = AvaStage(rise: false);
            try
            {
                host.Show(tokens[0]);
                Assert.True(host.Fading);
                host.Show(tokens[1]);
                Assert.Null(host.RiseStart);
                Assert.Null(host.CardLeaving);
                Assert.False(host.Rising);
                Assert.False(host.Fading);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            AvaArt.Animate = saved;
        }
    });

    /// <summary>An off-screen window with three 40 x 40 Battlegrounds tokens, their art in memory, and the preview layer.</summary>
    private static (Window Window, WpfHost Host, Border[] Tokens) WpfStage(bool rise)
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        var host = new WpfHost();
        var window = new Window
        {
            Content = new Grid { Children = { panel, host } }, Width = 900, Height = 700,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000,
            ShowActivated = false, ShowInTaskbar = false,
        };
        var tokens = Enumerable.Range(0, 3).Select(i =>
        {
            var id = Card();
            var load = WpfArt.GetAsync(ArtKind.Card, id);
            var loaded = new DispatcherFrame();
            var dispatcher = Dispatcher.CurrentDispatcher;
            _ = load.ContinueWith(_ => dispatcher.BeginInvoke(DispatcherPriority.Background, () => loaded.Continue = false), TaskScheduler.Default);
            Dispatcher.PushFrame(loaded);
            Assert.NotNull(load.Result);
            var token = new Border { Width = 40, Height = 40, Margin = new Thickness(0, 0, 0, 30), Background = Brushes.Transparent };
            WpfPreview.SetCardId(token, id);
            WpfPreview.SetRise(token, rise);
            panel.Children.Add(token);
            return token;
        }).ToArray();
        window.Show();
        WpfPump(DispatcherPriority.ApplicationIdle);
        Assert.All(tokens, t => Assert.True(WpfArt.Drawable(ArtKind.Card, WpfPreview.GetCardId(t)!)));
        return (window, host, tokens);
    }

    private static (AvaWindow Window, AvaHost Host, AvaBorder[] Tokens) AvaStage(bool rise)
    {
        var panel = new AvaStackPanel { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var host = new AvaHost();
        var window = new AvaWindow { Width = 900, Height = 700, Content = new AvaGrid { Children = { panel, host } } };
        var tokens = Enumerable.Range(0, 3).Select(_ =>
        {
            var id = Card();
            var load = AvaArt.GetAsync(ArtKind.Card, id);
            AvaUntil(() => load.IsCompleted);
            Assert.NotNull(load.Result);
            var token = new AvaBorder { Width = 40, Height = 40, Margin = new Avalonia.Thickness(0, 0, 0, 30), Background = Avalonia.Media.Brushes.Transparent };
            AvaPreview.SetCardId(token, id);
            AvaPreview.SetRise(token, rise);
            panel.Children.Add(token);
            return token;
        }).ToArray();
        window.Show();
        AvaDispatcher.UIThread.RunJobs();
        Assert.All(tokens, t => Assert.True(AvaArt.Drawable(ArtKind.Card, AvaPreview.GetCardId(t)!)));
        return (window, host, tokens);
    }

    /// <summary>A new card id with art on disk.</summary>
    private static string Card()
    {
        var id = "CARDRISE_" + Guid.NewGuid().ToString("N");
        var (_, file) = CardImageFiles.Art(ArtKind.Card, id, WpfArt.Locale, AppPaths.Images);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, Convert.FromBase64String(Png));
        return id;
    }

    private static WpfRect Bounds(FrameworkElement element, Visual host)
    {
        var rect = element.TransformToVisual(host).TransformBounds(new Rect(element.RenderSize));
        return new WpfRect(rect.X, rect.Y, rect.Width, rect.Height);
    }

    private static WpfRect Box(FrameworkElement layer) =>
        new(Canvas.GetLeft(layer), Canvas.GetTop(layer), double.IsNaN(layer.Width) ? layer.DesiredSize.Width : layer.Width,
            double.IsNaN(layer.Height) ? layer.DesiredSize.Height : layer.Height);

    private static AvaRect Bounds(AvaControl control, AvaControl host)
    {
        var rect = new Avalonia.Rect(control.Bounds.Size).TransformToAABB(Avalonia.VisualExtensions.TransformToVisual(control, host)!.Value);
        return new AvaRect(rect.X, rect.Y, rect.Width, rect.Height);
    }

    private static AvaRect Box(AvaControl layer) =>
        new(AvaCanvas.GetLeft(layer), AvaCanvas.GetTop(layer), double.IsNaN(layer.Width) ? layer.DesiredSize.Width : layer.Width,
            double.IsNaN(layer.Height) ? layer.DesiredSize.Height : layer.Height);

    /// <summary>
    /// Runs the WPF dispatcher (layout, render, animation ticks, timers) until <paramref name="done"/> holds, checked on
    /// every frame; the motions run on the wall clock, so the state ends the wait and 10 s only bounds a hang.
    /// </summary>
    private static void WpfUntil(Func<bool> done)
    {
        WpfPump(DispatcherPriority.ApplicationIdle);
        if (done())
        {
            return;
        }

        var pump = new DispatcherFrame();
        void Rendered(object? sender, EventArgs e)
        {
            if (done())
            {
                pump.Continue = false;
            }
        }

        CompositionTarget.Rendering += Rendered;
        var backstop = new DispatcherTimer(TimeSpan.FromSeconds(10), DispatcherPriority.Background, (_, _) => pump.Continue = false, Dispatcher.CurrentDispatcher);
        try
        {
            Dispatcher.PushFrame(pump);
        }
        finally
        {
            backstop.Stop();
            CompositionTarget.Rendering -= Rendered;
        }

        Assert.True(done(), "The awaited state did not come within 10 s.");
    }

    private static void WpfPump(DispatcherPriority priority)
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(priority, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    /// <summary>Runs the Avalonia dispatcher until <paramref name="done"/> holds, checked every 10 ms; 10 s only bounds a hang.</summary>
    private static void AvaUntil(Func<bool> done)
    {
        AvaDispatcher.UIThread.RunJobs();
        if (done())
        {
            return;
        }

        using var stop = new CancellationTokenSource();
        var poll = new AvaTimer(TimeSpan.FromMilliseconds(10), Avalonia.Threading.DispatcherPriority.Background, (_, _) =>
        {
            if (done())
            {
                stop.Cancel();
            }
        });
        using var backstop = AvaTimer.RunOnce(stop.Cancel, TimeSpan.FromSeconds(10));
        poll.Start();
        try
        {
            AvaDispatcher.UIThread.MainLoop(stop.Token);
        }
        finally
        {
            poll.Stop();
        }

        Assert.True(done(), "The awaited state did not come within 10 s.");
    }
}
