using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary>
/// Render-check scenes of where the Battlegrounds tab strip and the lobby panel sit on the screens players use (render
/// group <c>bglayout</c>), on the made-up lobby of <see cref="BgHubScenes"/> with the leaderboard guides on:
/// <c>overlay-bg-layout-16x9</c>, <c>-16x10</c>, <c>-21x9</c>, <c>-4x3</c> at overlay scales 0.7, 1 and 1.6
/// (<c>-s07</c>, <c>-s10</c>, <c>-s16</c>; every tab folded, the lobby as the screen has it) and at 1 with the Library
/// open (<c>-library</c>). The Timewarped cards' content has its own group (<c>timewarp</c>). The settings are put back.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderBgLayoutAsync(string folder, AppHost host, AppSettings settings)
    {
        var kept = (settings.OverlayScale, settings.BgHubTab, settings.BgLobbyCollapsed, settings.ShowBgHub, settings.ShowBgLobbyPanel, settings.ShowLeaderboardGuides);
        var moment = BgHubScenes.Lobby(host.Cards, mmr: false);
        try
        {
            (settings.ShowBgHub, settings.ShowBgLobbyPanel, settings.BgLobbyCollapsed, settings.ShowLeaderboardGuides) = (true, true, null, true);
            host.Overlay.SetRecentBattlegrounds(BgHubScenes.Games());
            foreach (var (name, width) in new[] { ("16x9", 1920), ("16x10", 1728), ("21x9", 2520), ("4x3", 1440) })
            {
                foreach (var size in new[] { 0.7, 1.0, 1.6 })
                {
                    settings.OverlayScale = size;
                    settings.BgHubTab = string.Empty;
                    await LayoutFrame($"overlay-bg-layout-{name}-s{(size * 10).ToString("00", CultureInfo.InvariantCulture)}.png", width, library: false);
                }

                settings.OverlayScale = 1.0;
                settings.BgHubTab = OverlayViewModel.HubLibrary;
                await LayoutFrame($"overlay-bg-layout-{name}-library.png", width, library: true);
                host.Overlay.CloseBrowser.Execute(null);
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Battlegrounds layout failed", ex);
        }
        finally
        {
            (settings.OverlayScale, settings.BgHubTab, settings.BgLobbyCollapsed, settings.ShowBgHub, settings.ShowBgLobbyPanel, settings.ShowLeaderboardGuides) = kept;
            host.Overlay.Update(LiveSnapshot.Empty, host.Cards, settings, null);
        }

        // The moment on a screen of this width, 1080 high, in a window of that size.
        async Task LayoutFrame(string file, int width, bool library)
        {
            var scale = OverlayViewModel.SurfaceScale(settings);
            host.Overlay.ArrangeLeaderboard(width / scale, 1080 / scale, settings);
            host.Overlay.Update(moment, host.Cards, settings, null);
            if (library)
            {
                host.Overlay.ShowHubTier.Execute(4);
            }

            var (sized, _) = OpenOverlay(host, settings, width, 1080);
            await Save(sized, Path.Combine(folder, file));
            sized.Close();
        }
    }

    /// <summary>Shows the moment on a screen <paramref name="width"/> x 1080: the surface first, which folds the lobby panel or not.</summary>
    private static void ShowBgMoment(AppHost host, AppSettings settings, OverlayView overlayView, LiveSnapshot snapshot, double width)
    {
        overlayView.Fit(width, 1080);
        var scale = OverlayViewModel.SurfaceScale(settings);
        host.Overlay.ArrangeLeaderboard(width / scale, 1080 / scale, settings);
        host.Overlay.Update(snapshot, host.Cards, settings, null);
        overlayView.Fit(width, 1080);
    }
}
