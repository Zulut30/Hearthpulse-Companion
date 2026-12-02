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
/// group <c>bgbar</c>): <c>overlay-bgbar</c> (the bar with the lobby's and the missing tribes, the rating and the
/// Timewarped cards), <c>overlay-bg-pool</c> (the minion pool at tier 3), <c>overlay-bg-timewarp</c> and
/// <c>-offline</c> (the Timewarped cards with the pool's numbers and without a connection), each with a 2x crop.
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
            _overlayViewModel.Update(snapshot, _cards, _settings, null);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bgbar.png"), 1920, 1080, 0);
            if (FindLogical<BattlegroundsBarPanel>(_overlay) is { } bar)
            {
                SaveScaled(bar, Path.Combine(folder, "overlay-bgbar-panel.png"));
            }

            if (FindLogical<BgTimewarpPanel>(_overlay)?.FindName("TimewarpCard") is FrameworkElement timewarp)
            {
                SaveScaled(timewarp, Path.Combine(folder, "overlay-bg-timewarp.png"));
            }

            _overlayViewModel.SelectTier.Execute(3);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bg-pool.png"), 1920, 1080, 0);
            if (FindLogical<BgMinionPoolPanel>(_overlay)?.FindName("PoolCard") is FrameworkElement pool)
            {
                SaveScaled(pool, Path.Combine(folder, "overlay-bg-pool-panel.png"));
            }

            _overlayViewModel.CloseBrowser.Execute(null);

            _overlayViewModel.Update(snapshot with { Battlegrounds = snapshot.Battlegrounds with { Timewarp = BgPoolScenes.Timewarp(_cards, OwnStatsState.Offline) } },
                _cards, _settings, null);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bg-timewarp-full.png"), 1920, 1080, 0);
            if (FindLogical<BgTimewarpPanel>(_overlay)?.FindName("TimewarpCard") is FrameworkElement offline)
            {
                SaveScaled(offline, Path.Combine(folder, "overlay-bg-timewarp-offline.png"));
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Battlegrounds bar and pools failed", ex);
        }
    }
}
