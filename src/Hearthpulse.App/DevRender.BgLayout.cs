using System.Globalization;
using System.IO;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// Render-check scenes of where the Battlegrounds tab strip and the lobby panel sit on the screens players use (render
/// group <c>bglayout</c>), on the made-up lobby of <see cref="BgHubScenes"/> with the leaderboard guides on:
/// <c>overlay-bg-layout-16x9</c>, <c>-16x10</c>, <c>-21x9</c>, <c>-4x3</c> at overlay scales 0.7, 1 and 1.6
/// (<c>-s07</c>, <c>-s10</c>, <c>-s16</c>; every tab folded, the lobby as the screen has it) and at 1 with the Library
/// open (<c>-library</c>). The Timewarped cards' content has its own group (<c>timewarp</c>). The settings are put back.
/// </summary>
public partial class App
{
    private async Task RenderBgLayoutAsync(string folder)
    {
        var kept = (_settings.OverlayScale, _settings.BgHubTab, _settings.BgLobbyCollapsed, _settings.ShowBgHub, _settings.ShowBgLobbyPanel, _settings.ShowLeaderboardGuides);
        try
        {
            (_settings.ShowBgHub, _settings.ShowBgLobbyPanel, _settings.BgLobbyCollapsed, _settings.ShowLeaderboardGuides) = (true, true, null, true);
            _overlayViewModel.SetRecentBattlegrounds(BgHubScenes.Games());
            var moment = BgHubScenes.Lobby(_cards, mmr: false);
            foreach (var (name, width) in new[] { ("16x9", 1920), ("16x10", 1728), ("21x9", 2520), ("4x3", 1440) })
            {
                foreach (var size in new[] { 0.7, 1.0, 1.6 })
                {
                    _settings.OverlayScale = size;
                    _settings.BgHubTab = string.Empty;
                    ShowBgMoment(moment, width);
                    await _overlay.RenderToFileAsync(Path.Combine(folder, $"overlay-bg-layout-{name}-s{(size * 10).ToString("00", CultureInfo.InvariantCulture)}.png"), width, 1080, 0);
                }

                _settings.OverlayScale = 1.0;
                _settings.BgHubTab = OverlayViewModel.HubLibrary;
                ShowBgMoment(moment, width);
                _overlayViewModel.ShowHubTier.Execute(4);
                await _overlay.RenderToFileAsync(Path.Combine(folder, $"overlay-bg-layout-{name}-library.png"), width, 1080, 0);
                _overlayViewModel.CloseBrowser.Execute(null);
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Battlegrounds layout failed", ex);
        }
        finally
        {
            (_settings.OverlayScale, _settings.BgHubTab, _settings.BgLobbyCollapsed, _settings.ShowBgHub, _settings.ShowBgLobbyPanel, _settings.ShowLeaderboardGuides) = kept;
            _overlayViewModel.Update(LiveSnapshot.Empty, _cards, _settings, null);
        }
    }

    /// <summary>Shows the moment on a screen <paramref name="width"/> x 1080: the surface first, which folds the lobby panel or not.</summary>
    private void ShowBgMoment(LiveSnapshot snapshot, double width)
    {
        var scale = OverlayViewModel.SurfaceScale(_settings);
        _overlayViewModel.ArrangeLeaderboard(width / scale, 1080 / scale, _settings);
        _overlayViewModel.Update(snapshot, _cards, _settings, null);
    }
}
