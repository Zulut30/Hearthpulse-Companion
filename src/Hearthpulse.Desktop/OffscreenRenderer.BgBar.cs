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
/// group <c>bgbar</c>), at the data copy's overlay scale: <c>overlay-bgbar</c> (the bar with the lobby's and the missing
/// tribes, the rating and the Timewarped cards), <c>overlay-bg-pool</c> (the minion pool at tier 3),
/// <c>overlay-bg-timewarp</c>, <c>-long</c> (44 tier 3 cards: the list scrolls inside the screen), <c>-offline</c>, <c>-nodata</c>, <c>-mixed</c>
/// (the Timewarped cards with the pool's numbers, a long list, without a connection, without tiers and with them on a mixed board), each with a crop, and
/// <c>overlay-bg-layout-16x10</c>, <c>-4x3</c>, <c>-21x9</c>: the pool open and the Timewarped cards in their default
/// state on those screens, 1080 high (the tab alone on 16:10 and 4:3, <c>overlay-bg-timewarp-tab</c>).
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderBgBarAsync(string folder, AppHost host, AppSettings settings, Window overlay, OverlayView overlayView)
    {
        var fold = settings.TimewarpCollapsed;
        try
        {
            var snapshot = LiveSnapshot.Empty with
            {
                Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Rating = new BattlegroundsRating(6751, 5210),
                Battlegrounds = BgPoolScenes.Bar() with { Timewarp = BgPoolScenes.Timewarp(host.Cards, OwnStatsState.Ok) },
            };
            ShowBgMoment(host, settings, overlayView, snapshot, 1920);
            await Save(overlay, Path.Combine(folder, "overlay-bgbar.png"));
            if (overlayView.GetVisualDescendants().OfType<BattlegroundsBarPanel>().FirstOrDefault() is { } bar)
            {
                SaveCrop(overlay, bar, Path.Combine(folder, "overlay-bgbar-panel.png"));
            }

            SaveTimewarp(overlay, overlayView, Path.Combine(folder, "overlay-bg-timewarp.png"));

            host.Overlay.SelectTier.Execute(3);
            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-bg-pool.png"));
            if (overlayView.GetVisualDescendants().OfType<BgMinionPoolPanel>().FirstOrDefault()?.FindControl<Control>("PoolCard") is { } pool)
            {
                SaveCrop(overlay, pool, Path.Combine(folder, "overlay-bg-pool-panel.png"));
            }

            foreach (var (name, width) in new[] { ("16x10", 1728), ("4x3", 1440), ("21x9", 2520) })
            {
                var scale = OverlayViewModel.SurfaceScale(settings);
                host.Overlay.ArrangeLeaderboard(width / scale, 1080 / scale, settings);
                host.Overlay.Update(snapshot, host.Cards, settings, null);
                var (sized, sizedView) = OpenOverlay(host, settings, width, 1080);
                await Save(sized, Path.Combine(folder, $"overlay-bg-layout-{name}.png"));
                if (name == "4x3")
                {
                    SaveTimewarp(sized, sizedView, Path.Combine(folder, "overlay-bg-timewarp-tab.png"));
                }

                sized.Close();
            }

            host.Overlay.CloseBrowser.Execute(null);
            // The open list at the copy's scale, whatever the screen would fold.
            settings.TimewarpCollapsed = false;
            ShowBgMoment(host, settings, overlayView, snapshot with { Battlegrounds = snapshot.Battlegrounds with { Timewarp = BgPoolScenes.Timewarp(host.Cards, OwnStatsState.Ok, tier3: 44) } }, 1920);
            await Save(overlay, Path.Combine(folder, "overlay-bg-timewarp-long-full.png"));
            SaveTimewarp(overlay, overlayView, Path.Combine(folder, "overlay-bg-timewarp-long.png"));

            ShowBgMoment(host, settings, overlayView, snapshot with { Battlegrounds = snapshot.Battlegrounds with { Timewarp = BgPoolScenes.Timewarp(host.Cards, OwnStatsState.Offline) } }, 1920);
            await Save(overlay, Path.Combine(folder, "overlay-bg-timewarp-offline-full.png"));
            SaveTimewarp(overlay, overlayView, Path.Combine(folder, "overlay-bg-timewarp-offline.png"));
            // The owner's case of 2026-12-03: no tiers for the mode, a mixed board, a long tier 3 (by tribe, the board's main tribe open).
            var mixed = new BgTableTribe("BEAST", 2, 6);
            ShowBgMoment(host, settings, overlayView, snapshot with { Battlegrounds = snapshot.Battlegrounds with { Timewarp = BgPoolScenes.Timewarp(host.Cards, OwnStatsState.Unsupported, tier3: 44) with { Table = mixed } } }, 1920);
            SaveTimewarp(overlay, overlayView, Path.Combine(folder, "overlay-bg-timewarp-nodata.png"));
            ShowBgMoment(host, settings, overlayView, snapshot with { Battlegrounds = snapshot.Battlegrounds with { Timewarp = BgPoolScenes.Timewarp(host.Cards, OwnStatsState.Ok) with { Table = mixed } } }, 1920);
            SaveTimewarp(overlay, overlayView, Path.Combine(folder, "overlay-bg-timewarp-mixed.png"));
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Battlegrounds bar and pools failed", ex);
        }
        finally
        {
            settings.TimewarpCollapsed = fold;
        }
    }

    /// <summary>Shows the moment on a screen <paramref name="width"/> x 1080: the surface first, which folds the Timewarped cards or not.</summary>
    private static void ShowBgMoment(AppHost host, AppSettings settings, OverlayView overlayView, LiveSnapshot snapshot, double width)
    {
        overlayView.Fit(width, 1080);
        var scale = OverlayViewModel.SurfaceScale(settings);
        host.Overlay.ArrangeLeaderboard(width / scale, 1080 / scale, settings);
        host.Overlay.Update(snapshot, host.Cards, settings, null);
        overlayView.Fit(width, 1080);
    }

    private static void SaveTimewarp(Window overlay, OverlayView overlayView, string path)
    {
        if (overlayView.GetVisualDescendants().OfType<BgTimewarpPanel>().FirstOrDefault()?.FindControl<Control>("TimewarpCard") is { } timewarp)
        {
            SaveCrop(overlay, timewarp, path);
        }
    }
}
