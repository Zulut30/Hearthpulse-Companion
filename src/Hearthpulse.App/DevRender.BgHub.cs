using System.Globalization;
using System.IO;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// Render-check scenes of the Battlegrounds hub ("bg-hub", task P2a) on the made-up lobby of <see cref="BgHubScenes"/>
/// (render group <c>bghub</c>), whole 1920 x 1080 frames at overlay scales 0.7, 1 and 1.6 (<c>-s07</c>, <c>-s10</c>,
/// <c>-s16</c>): <c>overlay-bghub-tiers</c> (tier 3), <c>-lobby-mmr</c> (ratings on) at every scale; at 1 also
/// <c>-tiers-current</c> (the tab as it opens, on the player's tier), <c>-tiers-tribe</c> (one tribe chosen),
/// <c>-strategies</c>, <c>-lobby</c> (ratings off), <c>-lobby-empty</c> (no games, tribes only seen in the tavern),
/// <c>-collapsed</c> and <c>-off</c> (the hub's setting off: the bar shows the turn). The theme is the run's
/// (<c>HEARTHPULSE_THEME</c>); the settings are put back.
/// </summary>
public partial class App
{
    private async Task RenderBgHubAsync(string folder)
    {
        var (scale, mmr, tab, collapsed, shown) = (_settings.OverlayScale, _settings.ShowBgOpponentMmr, _settings.BgHubTab, _settings.BgHubCollapsed, _settings.ShowBgHub);
        try
        {
            _settings.ShowBgHub = true;
            _overlayViewModel.SetRecentBattlegrounds(BgHubScenes.Games());
            foreach (var size in new[] { 1.0, 0.7, 1.6 })
            {
                _settings.OverlayScale = size;
                var tag = "-s" + (size * 10).ToString("00", CultureInfo.InvariantCulture);
                await HubFrame(folder, "tiers" + tag, OverlayViewModel.HubTiers, tier: 3, ratings: false);
                await HubFrame(folder, "lobby-mmr" + tag, OverlayViewModel.HubLobby, tier: 0, ratings: true);
                if (size != 1.0)
                {
                    continue;
                }

                await HubFrame(folder, "tiers-current" + tag, OverlayViewModel.HubTiers, tier: 4, ratings: false);
                _overlayViewModel.SelectTribe.Execute("MURLOC");
                await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bghub-tiers-tribe" + tag + ".png"), 1920, 1080, 0);
                _overlayViewModel.SelectTribe.Execute(string.Empty);
                await HubFrame(folder, "strategies" + tag, OverlayViewModel.HubStrategies, tier: 0, ratings: false);
                await HubFrame(folder, "lobby" + tag, OverlayViewModel.HubLobby, tier: 0, ratings: false);
                _overlayViewModel.SetRecentBattlegrounds([]);
                await HubFrame(folder, "lobby-empty" + tag, OverlayViewModel.HubLobby, tier: 0, ratings: false, confirmed: false);
                _overlayViewModel.SetRecentBattlegrounds(BgHubScenes.Games());
                _overlayViewModel.ToggleHub.Execute(null);
                _overlayViewModel.Update(BgHubScenes.Lobby(_cards, mmr: false), _cards, _settings, null);
                await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bghub-collapsed" + tag + ".png"), 1920, 1080, 0);
                _overlayViewModel.ToggleHub.Execute(null);
                _settings.ShowBgHub = false;
                _overlayViewModel.Update(BgHubScenes.Lobby(_cards, mmr: false), _cards, _settings, null);
                await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bghub-off" + tag + ".png"), 1920, 1080, 0);
                _settings.ShowBgHub = true;
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Battlegrounds hub failed", ex);
        }
        finally
        {
            (_settings.OverlayScale, _settings.ShowBgOpponentMmr, _settings.BgHubTab, _settings.BgHubCollapsed, _settings.ShowBgHub) = (scale, mmr, tab, collapsed, shown);
            _overlayViewModel.CloseBrowser.Execute(null);
            _overlayViewModel.Update(LiveSnapshot.Empty, _cards, _settings, null);
        }
    }

    /// <summary>The hub on <paramref name="tab"/> with tier <paramref name="tier"/> on show (0: none), drawn whole.</summary>
    private async Task HubFrame(string folder, string name, string tab, int tier, bool ratings, bool confirmed = true)
    {
        _settings.ShowBgOpponentMmr = ratings;
        // A new tab is saved, and the host then shows its own (empty) snapshot again, which closes the tier: the tab
        // first, the moment after it, the tier last (on "Tiers" it changes no setting).
        _overlayViewModel.SelectHubTab.Execute(tab);
        _overlayViewModel.Update(BgHubScenes.Lobby(_cards, ratings, confirmed), _cards, _settings, null);
        if (_overlayViewModel.SelectedTier != tier)
        {
            if (tier == 0)
            {
                _overlayViewModel.CloseBrowser.Execute(null);
            }
            else
            {
                _overlayViewModel.SelectTier.Execute(tier);
            }
        }

        await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bghub-" + name + ".png"), 1920, 1080, 0);
    }
}