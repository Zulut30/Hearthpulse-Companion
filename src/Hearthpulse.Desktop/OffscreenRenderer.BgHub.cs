using System.Globalization;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// Render-check scenes of the Battlegrounds tab strip ("bg-hub") and the lobby panel ("bg-lobby", task 2026-12-04) on
/// the made-up lobby of <see cref="BgHubScenes"/> (render group <c>bghub</c>), whole 1920 x 1080 frames at overlay
/// scales 0.7, 1 and 1.6 (<c>-s07</c>, <c>-s10</c>, <c>-s16</c>): <c>overlay-bghub-folded</c> (every tab folded, the
/// lobby as the screen has it), <c>-library</c> (tier 3) and <c>-lobby-mmr</c> (ratings on) at every scale; at 1 also
/// <c>-library-current</c> (on the player's tier), <c>-library-tribe</c> (one tribe chosen), <c>-library-multi</c> (tiers
/// 2-4, demons and murlocs; crop <c>overlay-bghub-library-multi-panel</c>), <c>-strategies</c>,
/// <c>-timewarp</c>, <c>-lobby-empty</c> (no games, tribes only seen in the tavern), <c>-lobby-folded</c> and <c>-off</c>
/// (both settings off), with crops <c>overlay-bghub-strip</c>, <c>-library-panel</c> and <c>-lobby-panel</c>. The theme
/// is the run's (<c>HEARTHPULSE_THEME</c>); the settings are put back.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderBgHubAsync(string folder, AppHost host, AppSettings settings, Window overlay, OverlayView overlayView)
    {
        var kept = (settings.OverlayScale, settings.ShowBgOpponentMmr, settings.BgHubTab, settings.BgLobbyCollapsed, settings.ShowBgHub, settings.ShowBgLobbyPanel);
        var hub = host.Overlay;
        try
        {
            (settings.ShowBgHub, settings.ShowBgLobbyPanel, settings.BgHubTab) = (true, true, string.Empty);
            hub.SetRecentBattlegrounds(BgHubScenes.Games());
            foreach (var size in new[] { 1.0, 0.7, 1.6 })
            {
                settings.OverlayScale = size;
                var tag = "-s" + (size * 10).ToString("00", CultureInfo.InvariantCulture);
                settings.BgLobbyCollapsed = null;
                await HubFrame("folded" + tag, string.Empty, tier: 0, ratings: false);
                if (size == 1.0)
                {
                    SaveHubPart(overlay, overlayView, "HubCard", Path.Combine(folder, "overlay-bghub-strip.png"));
                }

                await HubFrame("library" + tag, OverlayViewModel.HubLibrary, tier: 3, ratings: false);
                if (size == 1.0)
                {
                    SaveHubPart(overlay, overlayView, "HubCard", Path.Combine(folder, "overlay-bghub-library-panel.png"));
                }

                settings.BgLobbyCollapsed = false;
                await HubFrame("lobby-mmr" + tag, string.Empty, tier: 0, ratings: true);
                if (size != 1.0)
                {
                    continue;
                }

                SaveHubPart(overlay, overlayView, "LobbyCard", Path.Combine(folder, "overlay-bghub-lobby-panel.png"));
                await HubFrame("library-current" + tag, OverlayViewModel.HubLibrary, tier: 4, ratings: false);
                hub.SelectTribe.Execute("MURLOC");
                overlayView.Fit(1920, 1080);
                await Save(overlay, Path.Combine(folder, "overlay-bghub-library-tribe" + tag + ".png"));
                hub.SelectTribe.Execute(string.Empty);
                hub.ShowHubTier.Execute(2);
                hub.ShowHubTier.Execute(3);
                hub.SelectTribe.Execute("DEMON");
                hub.SelectTribe.Execute("MURLOC");
                overlayView.Fit(1920, 1080);
                await Save(overlay, Path.Combine(folder, "overlay-bghub-library-multi" + tag + ".png"));
                SaveHubPart(overlay, overlayView, "HubCard", Path.Combine(folder, "overlay-bghub-library-multi-panel.png"));
                hub.SelectTribe.Execute(string.Empty);
                await HubFrame("strategies" + tag, OverlayViewModel.HubStrategies, tier: 0, ratings: false);
                await HubFrame("timewarp" + tag, OverlayViewModel.HubTimewarp, tier: 0, ratings: false, timewarp: true);
                hub.SetRecentBattlegrounds([]);
                await HubFrame("lobby-empty" + tag, string.Empty, tier: 0, ratings: false, confirmed: false);
                hub.SetRecentBattlegrounds(BgHubScenes.Games());
                settings.BgLobbyCollapsed = true;
                await HubFrame("lobby-folded" + tag, string.Empty, tier: 0, ratings: false);
                (settings.ShowBgHub, settings.ShowBgLobbyPanel) = (false, false);
                await HubFrame("off" + tag, string.Empty, tier: 0, ratings: false);
                (settings.ShowBgHub, settings.ShowBgLobbyPanel) = (true, true);
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Battlegrounds tab strip and lobby failed", ex);
        }
        finally
        {
            (settings.OverlayScale, settings.ShowBgOpponentMmr, settings.BgHubTab, settings.BgLobbyCollapsed, settings.ShowBgHub, settings.ShowBgLobbyPanel) = kept;
            hub.CloseBrowser.Execute(null);
            hub.Update(LiveSnapshot.Empty, host.Cards, settings, null);
        }

        // The strip with a tab open (empty: all folded) and a tier on show (0: none), drawn whole on 16:9.
        async Task HubFrame(string name, string tab, int tier, bool ratings, bool confirmed = true, bool timewarp = false)
        {
            settings.ShowBgOpponentMmr = ratings;
            // A changed tab is saved, and the host then shows its own (empty) snapshot again, which closes the tier: the
            // tab first, the moment after it, the tier last.
            settings.BgHubTab = tab;
            var moment = BgHubScenes.Lobby(host.Cards, ratings, confirmed, timewarp ? BgPoolScenes.Timewarp(host.Cards, OwnStatsState.Ok) : null);
            ShowBgMoment(host, settings, overlayView, moment, 1920);
            if (tier == 0)
            {
                hub.CloseBrowser.Execute(null);
            }
            else
            {
                hub.SelectTier.Execute(tier);
            }

            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "overlay-bghub-" + name + ".png"));
        }
    }

    /// <summary>A crop of the strip's card ("HubCard") or the lobby panel's ("LobbyCard").</summary>
    private static void SaveHubPart(Window overlay, OverlayView overlayView, string part, string path)
    {
        UserControl? host = part == "HubCard"
            ? overlayView.GetVisualDescendants().OfType<BgHubPanel>().FirstOrDefault()
            : overlayView.GetVisualDescendants().OfType<BgLobbyPanel>().FirstOrDefault();
        if (host?.FindControl<Control>(part) is { } card)
        {
            SaveCrop(overlay, card, path);
        }
    }
}
