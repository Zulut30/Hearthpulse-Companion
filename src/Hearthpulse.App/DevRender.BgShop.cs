using System.IO;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// Render group <c>bgshop</c>: the tavern row on made-up recruit turns (<see cref="BgShopScene"/>) -
/// <c>overlay-shop-badges</c> (every capsule mark, "Stats only"), <c>-shop-badges-best</c> ("Mark the best"),
/// <c>overlay-shop-triple</c> (the triple rings), <c>overlay-timewarp-offer</c> (the Timewarped tavern's medals) and
/// <c>-timewarp-offer-offline</c> (its line without the pool's numbers). Same frames as the Avalonia renderer.
/// </summary>
public partial class App
{
    private async Task RenderBgShopAsync(string folder)
    {
        var hints = _settings.PickHints;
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
                _settings.PickHints = mode;
                var snapshot = LiveSnapshot.Empty with { Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Battlegrounds = view };
                _overlayViewModel.Update(snapshot, _cards, _settings, null);
                await _overlay.RenderToFileAsync(Path.Combine(folder, name + ".png"), 1920, 1080, 0);
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the tavern row failed", ex);
        }
        finally
        {
            _settings.PickHints = hints;
        }
    }
}
