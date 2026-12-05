using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// <c>overlay-timewarp-&lt;state&gt;-&lt;scale&gt;</c> (render group <c>timewarp</c>): the "Timewarped cards" tab's content
/// alone on the overlay's solid card, as the tab drops it down, at overlay scales 0.7, 1 and 1.6 (<c>070</c>, <c>100</c>,
/// <c>160</c>), on made-up moments (<see cref="BgPoolScenes"/>): <c>offer</c> (the Timewarped tavern open), <c>board</c>
/// (no offer, an Elemental board), <c>few</c> (the same with "Few games" open), <c>long</c> (44 tier 3 cards: the list
/// scrolls), <c>empty</c> (an empty board), <c>offline</c>, <c>nodata</c> (no tiers for the mode, a mixed board). Same
/// frames as the Avalonia ones.
/// </summary>
public partial class App
{
    private static readonly double[] TimewarpScales = [0.7, 1, 1.6];

    private async Task RenderTimewarpAsync(string folder)
    {
        var shown = _settings.ShowTimewarpPool;
        _settings.ShowTimewarpPool = true;
        try
        {
            foreach (var (name, timewarp, openFew) in BgPoolScenes.TimewarpTab(_cards))
            {
                // A new game first, so "Few games" starts folded.
                _overlayViewModel.Update(LiveSnapshot.Empty, _cards, _settings, null);
                _overlayViewModel.Update(BgPoolScenes.TimewarpMoment(timewarp), _cards, _settings, null);
                if (openFew)
                {
                    _overlayViewModel.ToggleTimewarpGroup.Execute("few");
                }

                var scale = new ScaleTransform();
                // The hub's inner width (272 less its 1 px side borders): the tab has no width of its own.
                var card = new Border { Child = new BgTimewarpPanel { DataContext = _overlayViewModel, Width = 270 }, LayoutTransform = scale, Margin = new Thickness(16) };
                card.SetResourceReference(FrameworkElement.StyleProperty, "OverlayCardSolid");
                var root = new Border { Child = card };
                root.SetResourceReference(Border.BackgroundProperty, "Bg");
                TextOptions.SetTextFormattingMode(root, TextFormattingMode.Display);
                Lay(root);
                // The portraits load in the background.
                await Task.Delay(2500);
                foreach (var factor in TimewarpScales)
                {
                    scale.ScaleX = scale.ScaleY = factor;
                    Lay(root);
                    Save(root, Path.Combine(folder, $"overlay-timewarp-{name}-{(factor * 100).ToString("000", CultureInfo.InvariantCulture)}.png"));
                }
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Timewarped cards failed", ex);
        }
        finally
        {
            _settings.ShowTimewarpPool = shown;
            _overlayViewModel.Update(LiveSnapshot.Empty, _cards, _settings, null);
        }

        static void Lay(FrameworkElement root)
        {
            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            root.Arrange(new Rect(root.DesiredSize));
            root.UpdateLayout();
        }
    }
}
