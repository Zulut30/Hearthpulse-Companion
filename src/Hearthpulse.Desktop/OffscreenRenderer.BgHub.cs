using System.Globalization;
using Avalonia.Controls;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// Render-check scenes of the Battlegrounds hub ("bg-hub", task P2a) on the made-up lobby of <see cref="BgHubScenes"/>
/// (render group <c>bghub</c>), whole 1920 x 1080 frames at overlay scales 0.7, 1 and 1.6 (<c>-s07</c>, <c>-s10</c>,
/// <c>-s16</c>): <c>overlay-bghub-tiers</c> (tier 3), <c>-lobby-mmr</c> (ratings on) at every scale; at 1 also
/// <c>-tiers-current</c> (the tab as it opens, on the player's tier), <c>-tiers-tribe</c> (one tribe chosen),
/// <c>-strategies</c>, <c>-lobby</c> (ratings off), <c>-lobby-empty</c> (no games, tribes only seen in the tavern),
/// <c>-collapsed</c> and <c>-off</c> (the hub's setting off: the bar shows the turn). The theme is the run's
/// (<c>HEARTHPULSE_THEME</c>); the settings are put back.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderBgHubAsync(string folder, AppHost host, AppSettings settings, Window overlay, OverlayView overlayView)
    {
        var (scale, mmr, tab, collapsed, shown) = (settings.OverlayScale, settings.ShowBgOpponentMmr, settings.BgHubTab, settings.BgHubCollapsed, settings.ShowBgHub);
        var hub = host.Overlay;
        try
        {
            settings.ShowBgHub = true;
            hub.SetRecentBattlegrounds(BgHubScenes.Games());
            foreach (var size in new[] { 1.0, 0.7, 1.6 })
            {
                settings.OverlayScale = size;
                var tag = "-s" + (size * 10).ToString("00", CultureInfo.InvariantCulture);
                await HubFrame("tiers" + tag, OverlayViewModel.HubTiers, tier: 3, ratings: false);
                await HubFrame("lobby-mmr" + tag, OverlayViewModel.HubLobby, tier: 0, ratings: true);
                if (size != 1.0)
                {
                    continue;
                }

                await HubFrame("tiers-current" + tag, OverlayViewModel.HubTiers, tier: 4, ratings: false);
                hub.SelectTribe.Execute("MURLOC");
                overlayView.Fit(1920, 1080);
                await Save(overlay, Path.Combine(folder, "overlay-bghub-tiers-tribe" + tag + ".png"));
                hub.SelectTribe.Execute(string.Empty);
                await HubFrame("strategies" + tag, OverlayViewModel.HubStrategies, tier: 0, ratings: false);
                await HubFrame("lobby" + tag, OverlayViewModel.HubLobby, tier: 0, ratings: false);
                hub.SetRecentBattlegrounds([]);
                await HubFrame("lobby-empty" + tag, OverlayViewModel.HubLobby, tier: 0, ratings: false, confirmed: false);
                hub.SetRecentBattlegrounds(BgHubScenes.Games());
                hub.ToggleHub.Execute(null);
                hub.Update(BgHubScenes.Lobby(host.Cards, mmr: false), host.Cards, settings, null);
                overlayView.Fit(1920, 1080);
                await Save(overlay, Path.Combine(folder, "overlay-bghub-collapsed" + tag + ".png"));
                hub.ToggleHub.Execute(null);
                settings.ShowBgHub = false;
                hub.Update(BgHubScenes.Lobby(host.Cards, mmr: false), host.Cards, settings, null);
                overlayView.Fit(1920, 1080);
                await Save(overlay, Path.Combine(folder, "overlay-bghub-off" + tag + ".png"));
                settings.ShowBgHub = true;
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Battlegrounds hub failed", ex);
        }
        finally
        {
            (settings.OverlayScale, settings.ShowBgOpponentMmr, settings.BgHubTab, settings.BgHubCollapsed, settings.ShowBgHub) = (scale, mmr, tab, collapsed, shown);
            hub.CloseBrowser.Execute(null);
            hub.Update(LiveSnapshot.Empty, host.Cards, settings, null);
        }

        // The hub on a tab with a tier on show (0: none), drawn whole.
        async Task HubFrame(string name, string tab, int tier, bool ratings, bool confirmed = true)
        {
            settings.ShowBgOpponentMmr = ratings;
            // A new tab is saved, and the host then shows its own (empty) snapshot again, which closes the tier: the tab
            // first, the moment after it, the tier last (on "Tiers" it changes no setting).
            hub.SelectHubTab.Execute(tab);
            hub.Update(BgHubScenes.Lobby(host.Cards, ratings, confirmed), host.Cards, settings, null);
            if (hub.SelectedTier != tier)
            {
                if (tier == 0)
                {
                    hub.CloseBrowser.Execute(null);
                }
                else
                {
                    hub.SelectTier.Execute(tier);
                }
            }

            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-bghub-" + name + ".png"));
        }
    }
}