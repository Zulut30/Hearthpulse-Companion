using Avalonia.Controls;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// Render-check scenes of the Battlegrounds bar and its pools on a made-up moment (<see cref="BgPoolScenes"/>, render
/// group <c>bgbar</c>): <c>overlay-bgbar</c> (the bar with the lobby's and the missing tribes, the rating and the
/// Timewarped cards), <c>overlay-bg-pool</c> (the minion pool at tier 3), <c>overlay-bg-timewarp</c> and
/// <c>-offline</c> (the Timewarped cards with the pool's numbers and without a connection), each with a crop.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderBgBarAsync(string folder, AppHost host, AppSettings settings, Window overlay, OverlayView overlayView)
    {
        try
        {
            var snapshot = LiveSnapshot.Empty with
            {
                Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Rating = new BattlegroundsRating(6751, 5210),
                Battlegrounds = BgPoolScenes.Bar() with { Timewarp = BgPoolScenes.Timewarp(host.Cards, OwnStatsState.Ok) },
            };
            host.Overlay.Update(snapshot, host.Cards, settings, null);
            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-bgbar.png"));
            if (overlayView.GetVisualDescendants().OfType<BattlegroundsBarPanel>().FirstOrDefault() is { } bar)
            {
                SaveCrop(overlay, bar, Path.Combine(folder, "overlay-bgbar-panel.png"));
            }

            if (overlayView.GetVisualDescendants().OfType<BgTimewarpPanel>().FirstOrDefault()?.FindControl<Control>("TimewarpCard") is { } timewarp)
            {
                SaveCrop(overlay, timewarp, Path.Combine(folder, "overlay-bg-timewarp.png"));
            }

            host.Overlay.SelectTier.Execute(3);
            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-bg-pool.png"));
            if (overlayView.GetVisualDescendants().OfType<BgMinionPoolPanel>().FirstOrDefault()?.FindControl<Control>("PoolCard") is { } pool)
            {
                SaveCrop(overlay, pool, Path.Combine(folder, "overlay-bg-pool-panel.png"));
            }

            host.Overlay.CloseBrowser.Execute(null);

            host.Overlay.Update(snapshot with { Battlegrounds = snapshot.Battlegrounds with { Timewarp = BgPoolScenes.Timewarp(host.Cards, OwnStatsState.Offline) } },
                host.Cards, settings, null);
            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-bg-timewarp-full.png"));
            if (overlayView.GetVisualDescendants().OfType<BgTimewarpPanel>().FirstOrDefault()?.FindControl<Control>("TimewarpCard") is { } offline)
            {
                SaveCrop(overlay, offline, Path.Combine(folder, "overlay-bg-timewarp-offline.png"));
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Battlegrounds bar and pools failed", ex);
        }
    }
}
