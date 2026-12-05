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
using AvaMotion = Hearthpulse.UI.Infrastructure.Motion;
using AvaObject = Avalonia.AvaloniaObject;
using AvaPose = Hearthpulse.UI.Controls.RisePose;
using AvaPreview = Hearthpulse.UI.Controls.CardPreview;
using AvaRect = Hearthpulse.UI.Controls.PreviewRect;
using AvaStackPanel = Avalonia.Controls.StackPanel;
using AvaTimer = Avalonia.Threading.DispatcherTimer;
using AvaWindow = Avalonia.Controls.Window;
using WpfArt = Hearthpulse.App.Infrastructure.CardArt;
using WpfHost = Hearthpulse.App.Controls.CardPreviewHost;
using WpfLayout = Hearthpulse.App.Controls.CardPreviewLayout;
using WpfMotion = Hearthpulse.App.Infrastructure.Motion;
using WpfPose = Hearthpulse.App.Controls.RisePose;
using WpfPreview = Hearthpulse.App.Controls.CardPreview;
using WpfRect = Hearthpulse.App.Controls.PreviewRect;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// AC10 of TASK-2026-12-05-bg-board-tokens: the full card rises out of a <c>CardPreview.Rise</c> element (scale 0.86,
/// shifted toward it by 0.2 / 0.22 of the distance, clamped to ±28 / ±32, transparent) to its place over
/// <c>Motion.Enter</c>; on a move to the next element the old card leaves toward its own element over <c>Motion.Fast</c>
/// on a second layer while the new one rises, never more than two cards; the same element again within the grace period
/// keeps its card; with motion off the card changes at once; a preview without the flag behaves as before. The stage
/// has the match page's set-up as well: a Battlegrounds token (<c>CardPreview.Battlegrounds</c>, its 280-wide render).
/// Both UIs.
/// </summary>
[Collection(MotionCollection.Name)]
public sealed class CardPreviewRiseTests
{
    /// <summary>A 4x4 PNG, the art every test card gets on disk.</summary>
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAK0lEQVR4nBXIMQEAMAzDsAArMJ8FFX6be+hRkn0jVCVjCHUuMITKRQ2h6gM5yCMxNa2/WQAAAABJRU5ErkJggg==";

    // The stage's tokens: two cards and a Battlegrounds card with the flag, two cards without it.
    private const int First = 0, Second = 1, Bg = 2, Plain = 3, OtherPlain = 4;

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
    public void Wpf_card_rises_and_the_old_one_leaves_toward_its_own_element() => WpfThread.RunFresh(() => WpfMotionOn(() =>
    {
        var (window, host, tokens) = WpfStage();
        try
        {
            var frame = (FrameworkElement)host.Children[0];
            var leaving = (FrameworkElement)host.Children[2];

            // The first token: the card rises from RiseFrom(token, card) over Enter; the preview itself does not fade.
            host.Show(tokens[First]);
            Assert.Equal(new WpfPose(0, 0, 1, 1), host.LastRise!.Value.To);
            Assert.Equal(WpfStart(tokens[First], host, frame), host.LastRise.Value.From);
            Assert.Equal(WpfMotion.Enter, host.LastRise.Value.Duration);
            Assert.Equal(1, host.Rises);
            Assert.False(host.HasAnimatedProperties);
            Assert.Null(host.CardLeaving);

            // The card itself moves: part way, transparent and smaller.
            WpfUntil(() => frame.Opacity is > 0 and < 1 && frame.RenderTransform.Value.M11 is > 0.86 and < 1);

            // The next token: the first card leaves toward its token over Fast under the new one, both on screen.
            var first = host.CardShown;
            host.Show(tokens[Second]);
            Assert.NotNull(first);
            Assert.Same(first, host.CardLeaving);
            Assert.NotSame(first, host.CardShown);
            Assert.Equal(WpfEnd(tokens[First], host, leaving), host.LastLeave!.Value.To);
            Assert.Equal(WpfMotion.Fast, host.LastLeave.Value.Duration);
            Assert.InRange(host.LastLeave.Value.From.Opacity, double.Epsilon, 1);
            Assert.True(leaving.HasAnimatedProperties);
            Assert.Equal(-1, Panel.GetZIndex(leaving));

            // The Battlegrounds token mid-leave: the leaving card goes at once, the second leaves, the 280-wide card rises.
            var second = host.CardShown;
            host.Show(tokens[Bg]);
            Assert.Same(second, host.CardLeaving);
            Assert.Equal(WpfLayout.BattlegroundsCardWidth, Box(frame).Width);
            Assert.Equal(WpfStart(tokens[Bg], host, frame), host.LastRise!.Value.From);

            // Both motions end: the leaving layer is gone, the card whole in its place.
            WpfUntil(() => host.CardLeaving is null && !frame.HasAnimatedProperties);
            Assert.Equal(Visibility.Collapsed, leaving.Visibility);
            Assert.Equal(1, frame.Opacity);
            Assert.Equal(Matrix.Identity, frame.RenderTransform.Value);

            // From the Battlegrounds card: it leaves at its own size, toward its token.
            var bg = host.CardShown;
            host.Show(tokens[First]);
            Assert.Same(bg, host.CardLeaving);
            Assert.Equal((WpfLayout.BattlegroundsCardWidth, WpfLayout.BattlegroundsCardHeight), (Box(leaving).Width, Box(leaving).Height));
            Assert.Equal(WpfEnd(tokens[Bg], host, leaving), host.LastLeave!.Value.To);
            WpfUntil(() => host.CardLeaving is null && !frame.HasAnimatedProperties);

            // The pointer leaves for good: the frame goes at once and its card leaves toward its token.
            var last = host.CardShown;
            var atHide = WpfLeavingWhenHidden(host, () => host.HideSoon(tokens[First]));
            Assert.Same(last, atHide);
            Assert.Equal(WpfEnd(tokens[First], host, leaving), host.LastLeave!.Value.To);
            WpfUntil(() => host.CardLeaving is null);
            Assert.Equal(Matrix.Identity, frame.RenderTransform.Value);
        }
        finally
        {
            window.Close();
        }
    }));

    [Fact]
    public void Wpf_the_same_element_within_the_grace_keeps_its_card_and_its_rise() => WpfThread.RunFresh(() => WpfMotionOn(() =>
    {
        var (window, host, tokens) = WpfStage();
        try
        {
            var frame = (FrameworkElement)host.Children[0];
            host.Show(tokens[First]);
            var rise = host.LastRise;
            host.HideSoon(tokens[First]);
            host.Show(tokens[First]);
            Assert.Null(host.CardLeaving);
            Assert.Equal(1, host.Rises);
            Assert.Equal(rise, host.LastRise);
            Assert.True(frame.HasAnimatedProperties);

            // The grace period ran out unused: the card stays.
            WpfUntil(() => !frame.HasAnimatedProperties);
            WpfPump(DispatcherPriority.ApplicationIdle);
            Assert.NotNull(host.CardShown);
            Assert.Null(host.CardLeaving);
        }
        finally
        {
            window.Close();
        }
    }));

    [Fact]
    public void Wpf_a_leave_starts_from_the_fading_preview_and_a_fade_in_takes_the_leaving_card_away() => WpfThread.RunFresh(() => WpfMotionOn(() =>
    {
        var (window, host, tokens) = WpfStage();
        try
        {
            // A card without the flag fades out after the grace; a token mid-fade: its card leaves as faint as it is.
            host.Show(tokens[Plain]);
            WpfUntil(() => host.Opacity == 1);
            host.HideSoon(tokens[Plain]);
            WpfUntil(() => host.Opacity is > 0.1 and < 0.9);
            var faded = host.Opacity;
            host.Show(tokens[First]);
            Assert.Equal(faded, host.LastLeave!.Value.From.Opacity, 6);
            Assert.Equal(1, host.Opacity);
            WpfUntil(() => host.CardLeaving is null && !((FrameworkElement)host.Children[0]).HasAnimatedProperties);

            // A risen card leaves; a card without the flag fading in meanwhile takes the leaving one away at once.
            Assert.NotNull(WpfLeavingWhenHidden(host, () => host.HideSoon(tokens[First])));
            Assert.NotNull(host.CardLeaving);
            host.Show(tokens[Plain]);
            Assert.True(host.HasAnimatedProperties);
            Assert.Null(host.CardLeaving);
        }
        finally
        {
            window.Close();
        }
    }));

    [Fact]
    public void Wpf_with_motion_off_the_card_changes_at_once_and_without_rise_the_preview_is_as_before() => WpfThread.RunFresh(() =>
    {
        var saved = WpfArt.Animate;
        try
        {
            WpfArt.Animate = static () => false;
            var (window, host, tokens) = WpfStage();
            try
            {
                var frame = (FrameworkElement)host.Children[0];
                host.Show(tokens[First]);
                var first = host.CardShown;
                host.Show(tokens[Bg]);
                Assert.NotSame(first, host.CardShown);
                Assert.Null(host.LastRise);
                Assert.Null(host.CardLeaving);
                Assert.Equal(0, host.Rises);
                Assert.False(frame.HasAnimatedProperties);
                Assert.False(host.HasAnimatedProperties);
                Assert.Equal(Matrix.Identity, frame.RenderTransform.Value);
            }
            finally
            {
                window.Close();
            }

            WpfArt.Animate = static () => true;
            (window, host, tokens) = WpfStage();
            try
            {
                var frame = (FrameworkElement)host.Children[0];
                host.Show(tokens[Plain]);
                Assert.True(host.HasAnimatedProperties);
                host.Show(tokens[OtherPlain]);
                Assert.Null(host.LastRise);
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
    public void Avalonia_card_rises_and_the_old_one_leaves_toward_its_own_control() => AvaloniaSkia.Run(() => AvaMotionOn(() =>
    {
        var (window, host, tokens) = AvaStage();
        try
        {
            var frame = (AvaControl)host.Children[0];
            var leaving = (AvaControl)host.Children[2];
            AvaObject[] watched = [host, frame, leaving];

            host.Show(tokens[First]);
            Assert.Equal(new AvaPose(0, 0, 1, 1), host.LastRise!.Value.To);
            Assert.Equal(AvaStart(tokens[First], host, frame), host.LastRise.Value.From);
            Assert.Equal(AvaMotion.Enter, host.LastRise.Value.Duration);
            Assert.Equal(1, host.Rises);
            Assert.True(host.Rising);
            Assert.False(host.Fading);
            Assert.Null(host.CardLeaving);

            AvaUntil(host, () => frame.Opacity is > 0 and < 1 && frame.RenderTransform!.Value.M11 is > 0.86 and < 1, watched);

            var first = host.CardShown;
            host.Show(tokens[Second]);
            Assert.NotNull(first);
            Assert.Same(first, host.CardLeaving);
            Assert.NotSame(first, host.CardShown);
            Assert.Equal(AvaEnd(tokens[First], host, leaving), host.LastLeave!.Value.To);
            Assert.Equal(AvaMotion.Fast, host.LastLeave.Value.Duration);
            Assert.InRange(host.LastLeave.Value.From.Opacity, double.Epsilon, 1);
            Assert.True(host.Rising);
            Assert.Equal(-1, leaving.ZIndex);

            var second = host.CardShown;
            host.Show(tokens[Bg]);
            Assert.Same(second, host.CardLeaving);
            Assert.Equal(AvaLayout.BattlegroundsCardWidth, Box(frame).Width);
            Assert.Equal(AvaStart(tokens[Bg], host, frame), host.LastRise!.Value.From);

            AvaUntil(host, () => host.CardLeaving is null && !host.Rising, watched);
            Assert.False(leaving.IsVisible);
            Assert.Equal(1, frame.Opacity);
            Assert.Equal(Avalonia.Matrix.Identity, frame.RenderTransform!.Value);

            var bg = host.CardShown;
            host.Show(tokens[First]);
            Assert.Same(bg, host.CardLeaving);
            Assert.Equal((AvaLayout.BattlegroundsCardWidth, AvaLayout.BattlegroundsCardHeight), (Box(leaving).Width, Box(leaving).Height));
            Assert.Equal(AvaEnd(tokens[Bg], host, leaving), host.LastLeave!.Value.To);
            AvaUntil(host, () => host.CardLeaving is null && !host.Rising, watched);

            var last = host.CardShown;
            var atHide = AvaLeavingWhenHidden(host, frame, () => host.HideSoon(tokens[First]));
            Assert.Same(last, atHide);
            Assert.Equal(AvaEnd(tokens[First], host, leaving), host.LastLeave!.Value.To);
            AvaUntil(host, () => host.CardLeaving is null, watched);
        }
        finally
        {
            window.Close();
        }
    }));

    [Fact]
    public void Avalonia_the_same_control_within_the_grace_keeps_its_card_and_its_rise() => AvaloniaSkia.Run(() => AvaMotionOn(() =>
    {
        var (window, host, tokens) = AvaStage();
        try
        {
            var frame = (AvaControl)host.Children[0];
            host.Show(tokens[First]);
            var rise = host.LastRise;
            host.HideSoon(tokens[First]);
            host.Show(tokens[First]);
            Assert.Null(host.CardLeaving);
            Assert.Equal(1, host.Rises);
            Assert.Equal(rise, host.LastRise);
            Assert.True(host.Rising);

            AvaUntil(host, () => !host.Rising, host, frame);
            AvaDispatcher.UIThread.RunJobs();
            Assert.NotNull(host.CardShown);
            Assert.Null(host.CardLeaving);
        }
        finally
        {
            window.Close();
        }
    }));

    [Fact]
    public void Avalonia_a_leave_starts_from_the_fading_preview_and_a_fade_in_takes_the_leaving_card_away() => AvaloniaSkia.Run(() => AvaMotionOn(() =>
    {
        var (window, host, tokens) = AvaStage();
        try
        {
            var frame = (AvaControl)host.Children[0];
            host.Show(tokens[Plain]);
            AvaUntil(host, () => host.Opacity == 1, host);
            host.HideSoon(tokens[Plain]);
            AvaUntil(host, () => host.Opacity is > 0.1 and < 0.9, host);
            var faded = host.Opacity;
            host.Show(tokens[First]);
            Assert.Equal(faded, host.LastLeave!.Value.From.Opacity, 6);
            Assert.Equal(1, host.Opacity);
            AvaUntil(host, () => host.CardLeaving is null && !host.Rising, host, frame);

            Assert.NotNull(AvaLeavingWhenHidden(host, frame, () => host.HideSoon(tokens[First])));
            Assert.NotNull(host.CardLeaving);
            host.Show(tokens[Plain]);
            Assert.True(host.Fading);
            Assert.Null(host.CardLeaving);
        }
        finally
        {
            window.Close();
        }
    }));

    [Fact]
    public void Avalonia_with_motion_off_the_card_changes_at_once_and_without_rise_the_preview_is_as_before() => AvaloniaSkia.Run(() =>
    {
        var saved = AvaArt.Animate;
        try
        {
            AvaArt.Animate = static () => false;
            var (window, host, tokens) = AvaStage();
            try
            {
                var frame = (AvaControl)host.Children[0];
                host.Show(tokens[First]);
                var first = host.CardShown;
                host.Show(tokens[Bg]);
                Assert.NotSame(first, host.CardShown);
                Assert.Null(host.LastRise);
                Assert.Null(host.CardLeaving);
                Assert.Equal(0, host.Rises);
                Assert.False(host.Rising);
                Assert.False(host.Fading);
                Assert.Equal(Avalonia.Matrix.Identity, frame.RenderTransform!.Value);
            }
            finally
            {
                window.Close();
            }

            AvaArt.Animate = static () => true;
            (window, host, tokens) = AvaStage();
            try
            {
                var frame = (AvaControl)host.Children[0];
                host.Show(tokens[Plain]);
                Assert.True(host.Fading);
                host.Show(tokens[OtherPlain]);
                Assert.Null(host.LastRise);
                Assert.Null(host.CardLeaving);
                Assert.False(host.Rising);
                Assert.False(host.Fading);
                Assert.Equal(Avalonia.Matrix.Identity, frame.RenderTransform!.Value);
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

    /// <summary>Which art each stage token previews and whether it rises.</summary>
    private static readonly (ArtKind Kind, bool Rise)[] Tokens =
        [(ArtKind.Card, true), (ArtKind.Card, true), (ArtKind.BattlegroundsZoom, true), (ArtKind.Card, false), (ArtKind.Card, false)];

    private static void WpfMotionOn(Action body)
    {
        var saved = WpfArt.Animate;
        WpfArt.Animate = static () => true;
        try
        {
            body();
        }
        finally
        {
            WpfArt.Animate = saved;
        }
    }

    private static void AvaMotionOn(Action body)
    {
        var saved = AvaArt.Animate;
        AvaArt.Animate = static () => true;
        try
        {
            body();
        }
        finally
        {
            AvaArt.Animate = saved;
        }
    }

    /// <summary>An off-screen window with the stage's 40 x 40 tokens, their art in memory, and the preview layer.</summary>
    private static (Window Window, WpfHost Host, Border[] Tokens) WpfStage()
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        var host = new WpfHost();
        var window = new Window
        {
            Content = new Grid { Children = { panel, host } }, Width = 900, Height = 760,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000,
            ShowActivated = false, ShowInTaskbar = false,
        };
        var tokens = Tokens.Select(t =>
        {
            var id = Card(t.Kind);
            var load = WpfArt.GetAsync(t.Kind, id);
            var loaded = new DispatcherFrame();
            var dispatcher = Dispatcher.CurrentDispatcher;
            _ = load.ContinueWith(_ => dispatcher.BeginInvoke(DispatcherPriority.Background, () => loaded.Continue = false), TaskScheduler.Default);
            Dispatcher.PushFrame(loaded);
            Assert.NotNull(load.Result);
            var token = new Border { Width = 40, Height = 40, Margin = new Thickness(0, 0, 0, 30), Background = Brushes.Transparent };
            WpfPreview.SetCardId(token, id);
            WpfPreview.SetRise(token, t.Rise);
            WpfPreview.SetBattlegrounds(token, t.Kind == ArtKind.BattlegroundsZoom);
            panel.Children.Add(token);
            Assert.True(WpfArt.Drawable(t.Kind, id));
            return token;
        }).ToArray();
        window.Show();
        WpfPump(DispatcherPriority.ApplicationIdle);
        return (window, host, tokens);
    }

    private static (AvaWindow Window, AvaHost Host, AvaBorder[] Tokens) AvaStage()
    {
        var panel = new AvaStackPanel { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var host = new AvaHost();
        var window = new AvaWindow { Width = 900, Height = 760, Content = new AvaGrid { Children = { panel, host } } };
        var tokens = Tokens.Select(t =>
        {
            var id = Card(t.Kind);
            var load = AvaArt.GetAsync(t.Kind, id);
            AvaWait(load);
            Assert.NotNull(load.Result);
            var token = new AvaBorder { Width = 40, Height = 40, Margin = new Avalonia.Thickness(0, 0, 0, 30), Background = Avalonia.Media.Brushes.Transparent };
            AvaPreview.SetCardId(token, id);
            AvaPreview.SetRise(token, t.Rise);
            AvaPreview.SetBattlegrounds(token, t.Kind == ArtKind.BattlegroundsZoom);
            panel.Children.Add(token);
            Assert.True(AvaArt.Drawable(t.Kind, id));
            return token;
        }).ToArray();
        window.Show();
        AvaDispatcher.UIThread.RunJobs();
        return (window, host, tokens);
    }

    /// <summary>A new card id with art on disk.</summary>
    private static string Card(ArtKind kind)
    {
        var id = "CARDRISE_" + Guid.NewGuid().ToString("N");
        var (_, file) = CardImageFiles.Art(kind, id, WpfArt.Locale, AppPaths.Images);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, Convert.FromBase64String(Png));
        return id;
    }

    /// <summary>Where a rise out of <paramref name="token"/> starts for the card at <paramref name="layer"/>'s place.</summary>
    private static WpfPose WpfStart(FrameworkElement token, Visual host, FrameworkElement layer)
    {
        var (x, y, scale) = WpfLayout.RiseFrom(Bounds(token, host), Box(layer));
        return new WpfPose(x, y, scale, 0);
    }

    /// <summary>Where a leave toward <paramref name="token"/> ends for the card at <paramref name="layer"/>'s place.</summary>
    private static WpfPose WpfEnd(FrameworkElement token, Visual host, FrameworkElement layer) => WpfStart(token, host, layer);

    private static AvaPose AvaStart(AvaControl token, AvaControl host, AvaControl layer)
    {
        var (x, y, scale) = AvaLayout.RiseFrom(Bounds(token, host), Box(layer));
        return new AvaPose(x, y, scale, 0);
    }

    private static AvaPose AvaEnd(AvaControl token, AvaControl host, AvaControl layer) => AvaStart(token, host, layer);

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
    /// Runs <paramref name="hide"/> (a <c>HideSoon</c>) and the dispatcher until the grace period hides the frame; returns
    /// the leaving card at that moment, read in the frame's own visibility change.
    /// </summary>
    private static ImageSource? WpfLeavingWhenHidden(WpfHost host, Action hide)
    {
        var frame = (FrameworkElement)host.Children[0];
        ImageSource? atHide = null;
        var hidden = false;
        var visibility = DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(FrameworkElement));
        void Changed(object? sender, EventArgs e)
        {
            if (frame.Visibility != Visibility.Visible && !hidden)
            {
                hidden = true;
                atHide = host.CardLeaving;
            }
        }

        visibility.AddValueChanged(frame, Changed);
        try
        {
            hide();
            WpfUntil(() => hidden);
        }
        finally
        {
            visibility.RemoveValueChanged(frame, Changed);
        }

        return atHide;
    }

    private static Avalonia.Media.IImage? AvaLeavingWhenHidden(AvaHost host, AvaControl frame, Action hide)
    {
        Avalonia.Media.IImage? atHide = null;
        var hidden = false;
        void Changed(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == Avalonia.Visual.IsVisibleProperty && !frame.IsVisible && !hidden)
            {
                hidden = true;
                atHide = host.CardLeaving;
            }
        }

        frame.PropertyChanged += Changed;
        try
        {
            hide();
            AvaUntil(host, () => hidden, frame);
        }
        finally
        {
            frame.PropertyChanged -= Changed;
        }

        return atHide;
    }

    /// <summary>
    /// Runs the WPF dispatcher (layout, render, animation ticks, timers) until <paramref name="done"/> holds, checked on
    /// every frame: animation clocks and their Completed handlers move only on a frame. The motions run on the wall clock,
    /// so the state ends the wait and 10 s only bounds a hang.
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

    /// <summary>
    /// Runs the Avalonia dispatcher until <paramref name="done"/> holds, checked on each change of a
    /// <paramref name="watched"/> object (an animation tick, a visibility change) and at the end of each of the host's
    /// motions; 10 s only bounds a hang.
    /// </summary>
    private static void AvaUntil(AvaHost host, Func<bool> done, params AvaObject[] watched)
    {
        AvaDispatcher.UIThread.RunJobs();
        if (done())
        {
            return;
        }

        using var stop = new CancellationTokenSource();
        var waiting = true;
        void Check()
        {
            // A check posted at a motion's end may run after the wait is over.
            if (waiting && done())
            {
                stop.Cancel();
            }
        }

        void Changed(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e) => Check();
        void Ended(object? sender, EventArgs e) => AvaDispatcher.UIThread.Post(Check);
        foreach (var item in watched)
        {
            item.PropertyChanged += Changed;
        }

        host.MotionEnded += Ended;
        try
        {
            using var backstop = AvaTimer.RunOnce(stop.Cancel, TimeSpan.FromSeconds(10));
            AvaDispatcher.UIThread.MainLoop(stop.Token);
        }
        finally
        {
            waiting = false;
            host.MotionEnded -= Ended;
            foreach (var item in watched)
            {
                item.PropertyChanged -= Changed;
            }
        }

        Assert.True(done(), "The awaited state did not come within 10 s.");
    }

    /// <summary>Runs the Avalonia dispatcher until <paramref name="task"/> ends; 10 s only bounds a hang.</summary>
    private static void AvaWait(Task task)
    {
        if (!task.IsCompleted)
        {
            using var stop = new CancellationTokenSource();
            var waiting = true;
            _ = task.ContinueWith(_ => AvaDispatcher.UIThread.Post(() =>
            {
                if (waiting)
                {
                    stop.Cancel();
                }
            }), TaskScheduler.Default);
            using (AvaTimer.RunOnce(stop.Cancel, TimeSpan.FromSeconds(10)))
            {
                AvaDispatcher.UIThread.MainLoop(stop.Token);
            }

            waiting = false;
        }

        Assert.True(task.IsCompleted, "The art did not load within 10 s.");
    }
}
