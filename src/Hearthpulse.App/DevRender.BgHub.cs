using System.Globalization;
using System.IO;
using System.Windows;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// Render-check scenes of the Battlegrounds tab strip ("bg-hub") and the lobby panel ("bg-lobby", task 2026-12-04) on
/// the made-up lobby of <see cref="BgHubScenes"/> (render group <c>bghub</c>), whole 1920 x 1080 frames at overlay
/// scales 0.7, 1 and 1.6 (<c>-s07</c>, <c>-s10</c>, <c>-s16</c>): <c>overlay-bghub-folded</c> (every tab folded, the
/// lobby as the screen has it), <c>-library</c> (tier 3) and <c>-lobby-mmr</c> (ratings on) at every scale; at 1 also
/// <c>-library-current</c> (on the player's tier), <c>-library-tribe</c> (one tribe chosen), <c>-library-multi</c> (tiers
/// 2-4, demons and murlocs; 2x crop <c>overlay-bghub-library-multi-panel</c>), <c>-strategies</c>,
/// <c>-timewarp</c>, <c>-lobby-empty</c> (no games, tribes only seen in the tavern), <c>-lobby-folded</c> and <c>-off</c>
/// (both settings off), with 2x crops <c>overlay-bghub-strip</c>, <c>-library-panel</c> and <c>-lobby-panel</c>. The
/// theme is the run's (<c>HEARTHPULSE_THEME</c>); the settings are put back.
/// </summary>
public partial class App
{
    private async Task RenderBgHubAsync(string folder)
    {
        var kept = (_settings.OverlayScale, _settings.ShowBgOpponentMmr, _settings.BgHubTab, _settings.BgLobbyCollapsed, _settings.ShowBgHub, _settings.ShowBgLobbyPanel);
        try
        {
            (_settings.ShowBgHub, _settings.ShowBgLobbyPanel, _settings.BgHubTab) = (true, true, string.Empty);
            _overlayViewModel.SetRecentBattlegrounds(BgHubScenes.Games());
            foreach (var size in new[] { 1.0, 0.7, 1.6 })
            {
                _settings.OverlayScale = size;
                var tag = "-s" + (size * 10).ToString("00", CultureInfo.InvariantCulture);
                _settings.BgLobbyCollapsed = null;
                await HubFrame(folder, "folded" + tag, string.Empty, tier: 0, ratings: false);
                if (size == 1.0)
                {
                    SaveHubPart("HubCard", folder, "overlay-bghub-strip.png");
                }

                await HubFrame(folder, "library" + tag, OverlayViewModel.HubLibrary, tier: 3, ratings: false);
                if (size == 1.0)
                {
                    SaveHubPart("HubCard", folder, "overlay-bghub-library-panel.png");
                }

                _settings.BgLobbyCollapsed = false;
                await HubFrame(folder, "lobby-mmr" + tag, string.Empty, tier: 0, ratings: true);
                if (size != 1.0)
                {
                    continue;
                }

                SaveHubPart("LobbyCard", folder, "overlay-bghub-lobby-panel.png");
                await HubFrame(folder, "library-current" + tag, OverlayViewModel.HubLibrary, tier: 4, ratings: false);
                _overlayViewModel.SelectTribe.Execute("MURLOC");
                await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bghub-library-tribe" + tag + ".png"), 1920, 1080, 0);
                _overlayViewModel.SelectTribe.Execute(string.Empty);
                _overlayViewModel.ShowHubTier.Execute(2);
                _overlayViewModel.ShowHubTier.Execute(3);
                _overlayViewModel.SelectTribe.Execute("DEMON");
                _overlayViewModel.SelectTribe.Execute("MURLOC");
                await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bghub-library-multi" + tag + ".png"), 1920, 1080, 0);
                SaveHubPart("HubCard", folder, "overlay-bghub-library-multi-panel.png");
                _overlayViewModel.SelectTribe.Execute(string.Empty);
                await HubFrame(folder, "strategies" + tag, OverlayViewModel.HubStrategies, tier: 0, ratings: false);
                await HubFrame(folder, "timewarp" + tag, OverlayViewModel.HubTimewarp, tier: 0, ratings: false, timewarp: true);
                _overlayViewModel.SetRecentBattlegrounds([]);
                await HubFrame(folder, "lobby-empty" + tag, string.Empty, tier: 0, ratings: false, confirmed: false);
                _overlayViewModel.SetRecentBattlegrounds(BgHubScenes.Games());
                _settings.BgLobbyCollapsed = true;
                await HubFrame(folder, "lobby-folded" + tag, string.Empty, tier: 0, ratings: false);
                (_settings.ShowBgHub, _settings.ShowBgLobbyPanel) = (false, false);
                await HubFrame(folder, "off" + tag, string.Empty, tier: 0, ratings: false);
                (_settings.ShowBgHub, _settings.ShowBgLobbyPanel) = (true, true);
            }
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the Battlegrounds tab strip and lobby failed", ex);
        }
        finally
        {
            (_settings.OverlayScale, _settings.ShowBgOpponentMmr, _settings.BgHubTab, _settings.BgLobbyCollapsed, _settings.ShowBgHub, _settings.ShowBgLobbyPanel) = kept;
            _overlayViewModel.CloseBrowser.Execute(null);
            _overlayViewModel.Update(LiveSnapshot.Empty, _cards, _settings, null);
        }
    }

    /// <summary>
    /// The strip with <paramref name="tab"/> open (empty: all folded) and tier <paramref name="tier"/> on show (0: none),
    /// drawn whole on 16:9 at the settings' overlay scale.
    /// </summary>
    private async Task HubFrame(string folder, string name, string tab, int tier, bool ratings, bool confirmed = true, bool timewarp = false)
    {
        _settings.ShowBgOpponentMmr = ratings;
        // A changed tab is saved, and the host then shows its own (empty) snapshot again, which closes the tier: the tab
        // first, the moment after it, the tier last.
        _settings.BgHubTab = tab;
        var moment = BgHubScenes.Lobby(_cards, ratings, confirmed, timewarp ? BgPoolScenes.Timewarp(_cards, OwnStatsState.Ok) : null);
        ShowBgMoment(moment, 1920);
        if (tier == 0)
        {
            _overlayViewModel.CloseBrowser.Execute(null);
        }
        else
        {
            _overlayViewModel.SelectTier.Execute(tier);
        }

        await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-bghub-" + name + ".png"), 1920, 1080, 0);
    }

    /// <summary>A 2x crop of the strip's card ("HubCard") or the lobby panel's ("LobbyCard").</summary>
    private void SaveHubPart(string part, string folder, string name)
    {
        var host = part == "HubCard" ? (FrameworkElement?)FindLogical<BgHubPanel>(_overlay) : FindLogical<BgLobbyPanel>(_overlay);
        if (host?.FindName(part) is FrameworkElement card)
        {
            SaveScaled(card, Path.Combine(folder, name));
        }
    }
}
