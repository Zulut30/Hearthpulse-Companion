using Avalonia.Controls;
using Hearthpulse.Core;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// Render group <c>bgshop</c>: the tavern row on made-up recruit turns (<see cref="BgShopScene"/>) -
/// <c>overlay-shop-badges</c> (every capsule mark, "Stats only"), <c>-shop-badges-best</c> ("Mark the best"),
/// <c>overlay-shop-triple</c> (the triple rings), <c>overlay-timewarp-offer</c> (the Timewarped tavern's medals) and
/// <c>-timewarp-offer-offline</c> (its line without the pool's numbers). Same frames as the WPF renderer.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderBgShopAsync(string folder, AppHost host, AppSettings settings, Window overlay, OverlayView overlayView)
    {
        var hints = settings.PickHints;
        try
        {
            foreach (var (name, view, mode) in new[]
                     {
                         ("overlay-shop-badges", BgShopScene.Marks(), PickHints.StatsOnly),
                         ("overlay-shop-badges-best", BgShopScene.Marks(), PickHints.Highlight),
                         ("overlay-shop-triple", BgShopScene.Triples(), PickHints.StatsOnly),
                         ("overlay-timewarp-offer", BgShopScene.Timewarp(OwnStatsState.Ok), PickHints.StatsOnly),
                         ("overlay-timewarp-offer-offline", BgShopScene.Timewarp(OwnStatsState.Offline), PickHints.StatsOnly),
                     })
            {
                settings.PickHints = mode;
                var snapshot = LiveSnapshot.Empty with { Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Battlegrounds = view };
                host.Overlay.Update(snapshot, host.Cards, settings, null);
                overlayView.Fit(1920, 1080);
                await Save(overlay, Path.Combine(folder, name + ".png"));
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the tavern row failed", ex);
        }
        finally
        {
            settings.PickHints = hints;
        }
    }
}
