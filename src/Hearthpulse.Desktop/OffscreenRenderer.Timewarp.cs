using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// <c>overlay-timewarp-&lt;state&gt;-&lt;scale&gt;</c> (render group <c>timewarp</c>): the "Timewarped cards" tab's content
/// alone on the overlay's solid card, as the tab drops it down, at overlay scales 0.7, 1 and 1.6 (<c>070</c>, <c>100</c>,
/// <c>160</c>), on the made-up moments of <see cref="BgPoolScenes.TimewarpTab"/>. Same frames as the WPF ones.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static readonly double[] TimewarpScales = [0.7, 1, 1.6];

    private static async Task RenderTimewarpAsync(AppHost host, string folder)
    {
        var settings = host.Settings;
        var shown = settings.ShowTimewarpPool;
        settings.ShowTimewarpPool = true;
        try
        {
            foreach (var (name, timewarp, openFew) in BgPoolScenes.TimewarpTab(host.Cards))
            {
                // A new game first, so "Few games" starts folded.
                host.Overlay.Update(LiveSnapshot.Empty, host.Cards, settings, null);
                host.Overlay.Update(BgPoolScenes.TimewarpMoment(timewarp), host.Cards, settings, null);
                if (openFew)
                {
                    host.Overlay.ToggleTimewarpGroup.Execute("few");
                }

                foreach (var factor in TimewarpScales)
                {
                    // The hub's inner width (272 less its 1 px side borders): the tab has no width of its own.
                    var card = new Border
                    {
                        Child = new LayoutTransformControl { LayoutTransform = new ScaleTransform(factor, factor), Child = new BgTimewarpPanel { DataContext = host.Overlay, Width = 270 } },
                        Margin = new Thickness(16),
                        Background = ThemeBrushes.Get("OverlayPanelSolid"),
                        BorderBrush = ThemeBrushes.Get("OverlayEdge"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(8),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Top,
                    };
                    var window = new Window { Width = 800, Height = 1400, Content = card, Background = ThemeBrushes.Get("Bg") };
                    window.Show();
                    Dispatcher.UIThread.RunJobs();
                    // The window takes the card's size, so the frame has no empty margin to the right or below.
                    window.Width = Math.Ceiling(card.Bounds.Width + 32);
                    window.Height = Math.Ceiling(card.Bounds.Height + 32);
                    await Save(window, Path.Combine(folder, $"overlay-timewarp-{name}-{(factor * 100).ToString("000", CultureInfo.InvariantCulture)}.png"));
                    window.Close();
                }
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Timewarped cards failed", ex);
        }
        finally
        {
            settings.ShowTimewarpPool = shown;
            host.Overlay.Update(LiveSnapshot.Empty, host.Cards, settings, null);
        }
    }
}
