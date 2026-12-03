using System.IO;
using System.Windows;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// Render-check scenes of the Battlegrounds bar and its pools on a made-up moment (<see cref="BgPoolScenes"/>, render
/// group <c>bgbar</c>), at the data copy's overlay scale: <c>overlay-bgbar</c> (the bar with the lobby's and the missing
/// tribes, the rating and the Timewarped cards), <c>overlay-bg-pool</c> (the minion pool at tier 3),
/// <c>overlay-bg-timewarp</c>, <c>-long</c> (44 tier 3 cards: the list scrolls inside the screen), <c>-offline</c>, <c>-nodata</c>, <c>-mixed</c>
/// (the Timewarped cards with the pool's numbers, a long list, without a connection, without tiers and with them on a mixed board), each with a 2x crop, and
/// <c>overlay-bg-layout-16x10</c>, <c>-4x3</c>, <c>-21x9</c>: the pool open and the Timewarped cards in their default
/// state on those screens, 1080 high (the tab alone on 16:10 and 4:3, <c>overlay-bg-timewarp-tab</c>).
/// </summary>
public partial class App
{
    private async Task RenderBgBarAsync(string folder)
    {
        try
        {
            var snapshot = LiveSnapshot.Empty with
            {
                Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Rating = new BattlegroundsRating(6751, 5210),
                Battlegrounds = BgPoolScenes.Bar() with { Timewarp = BgPoolScenes.Timewarp(_cards, OwnStatsState.Ok) },
            };
            ShowBgMoment(snapshot, 1920);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bgbar.png"), 1920, 1080, 0);
            if (FindLogical<BattlegroundsBarPanel>(_overlay) is { } bar)
            {
                SaveScaled(bar, Path.Combine(folder, "overlay-bgbar-panel.png"));
            }

            SaveTimewarp(folder, "overlay-bg-timewarp.png");

            _overlayViewModel.SelectTier.Execute(3);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bg-pool.png"), 1920, 1080, 0);
            if (FindLogical<BgMinionPoolPanel>(_overlay)?.FindName("PoolCard") is FrameworkElement pool)
            {
                SaveScaled(pool, Path.Combine(folder, "overlay-bg-pool-panel.png"));
            }

            foreach (var (name, width) in new[] { ("16x10", 1728), ("4x3", 1440), ("21x9", 2520) })
            {
                ShowBgMoment(snapshot, width);
                await _overlay.RenderToFileAsync(Path.Combine(folder, $"overlay-bg-layout-{name}.png"), width, 1080, 0);
                if (name == "4x3")
                {
                    SaveTimewarp(folder, "overlay-bg-timewarp-tab.png");
                }
            }

            _overlayViewModel.CloseBrowser.Execute(null);
            // The open list at the copy's scale, whatever the screen would fold.
            var fold = _settings.TimewarpCollapsed;
            _settings.TimewarpCollapsed = false;
            ShowBgMoment(snapshot with { Battlegrounds = snapshot.Battlegrounds with { Timewarp = BgPoolScenes.Timewarp(_cards, OwnStatsState.Ok, tier3: 44) } }, 1920);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bg-timewarp-long-full.png"), 1920, 1080, 0);
            SaveTimewarp(folder, "overlay-bg-timewarp-long.png");

            ShowBgMoment(snapshot with { Battlegrounds = snapshot.Battlegrounds with { Timewarp = BgPoolScenes.Timewarp(_cards, OwnStatsState.Offline) } }, 1920);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bg-timewarp-offline-full.png"), 1920, 1080, 0);
            SaveTimewarp(folder, "overlay-bg-timewarp-offline.png");
            // The owner's case of 2026-12-03: no tiers for the mode, a mixed board, a long tier 3 (by tribe, the board's main tribe open).
            var mixed = new BgTableTribe("BEAST", 2, 6);
            ShowBgMoment(snapshot with { Battlegrounds = snapshot.Battlegrounds with { Timewarp = BgPoolScenes.Timewarp(_cards, OwnStatsState.Unsupported, tier3: 44) with { Table = mixed } } }, 1920);
            SaveTimewarp(folder, "overlay-bg-timewarp-nodata.png");
            ShowBgMoment(snapshot with { Battlegrounds = snapshot.Battlegrounds with { Timewarp = BgPoolScenes.Timewarp(_cards, OwnStatsState.Ok) with { Table = mixed } } }, 1920);
            SaveTimewarp(folder, "overlay-bg-timewarp-mixed.png");
            _settings.TimewarpCollapsed = fold;
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Battlegrounds bar and pools failed", ex);
        }
    }

    /// <summary>Shows the moment on a screen <paramref name="width"/> x 1080: the surface first, which folds the Timewarped cards or not.</summary>
    private void ShowBgMoment(LiveSnapshot snapshot, double width)
    {
        var scale = OverlayViewModel.SurfaceScale(_settings);
        _overlayViewModel.ArrangeLeaderboard(width / scale, 1080 / scale, _settings);
        _overlayViewModel.Update(snapshot, _cards, _settings, null);
    }

    private void SaveTimewarp(string folder, string name)
    {
        if (FindLogical<BgTimewarpPanel>(_overlay)?.FindName("TimewarpCard") is FrameworkElement timewarp)
        {
            SaveScaled(timewarp, Path.Combine(folder, name));
        }
    }
}
