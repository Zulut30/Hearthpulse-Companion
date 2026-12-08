using Avalonia.Controls;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary><c>--render-ui</c>: the Constructed panels under hostile data (<see cref="ConstructedStressScene"/>).</summary>
internal static partial class OffscreenRenderer
{
    /// <summary>
    /// <c>overlay-constructed-stress</c> at the data copy's overlay scale, then at 0.6 and 1.6 (<c>-s06</c>, <c>-s16</c>);
    /// the settings are put back. Skipped without a card database.
    /// </summary>
    private static async Task RenderConstructedStressAsync(AppHost host, AppSettings settings, OverlayView overlayView, Window overlay, string folder)
    {
        if (ConstructedStressScene.Build(host.Cards) is not { } view)
        {
            Console.WriteLine("overlay-constructed-stress: no card database, skipped");
            return;
        }

        var snapshot = LiveSnapshot.Empty with { Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED", Constructed = view };
        var scale = settings.OverlayScale;
        try
        {
            foreach (var (size, tag) in new[] { (scale, string.Empty), (0.6, "-s06"), (1.6, "-s16") })
            {
                settings.OverlayScale = size;
                host.Overlay.Update(snapshot, host.Cards, settings, null);
                overlayView.Fit(1920, 1080);
                await Save(overlay, Path.Combine(folder, "overlay-constructed-stress" + tag + ".png"));
            }
        }
        finally
        {
            settings.OverlayScale = scale;
            host.Overlay.Update(snapshot, host.Cards, settings, null);
            overlayView.Fit(1920, 1080);
        }
    }
}
