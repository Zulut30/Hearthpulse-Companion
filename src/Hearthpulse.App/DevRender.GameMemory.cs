using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary>
/// Render-check scenes of a system that cannot read the game client (render group <c>nomemory</c>): the view models are
/// told so (<c>GameMemorySupported = false</c>) on this Windows build, and the places that would wait for a value from the
/// client say why none comes. Main window: <c>main-nomemory-overview</c>, <c>-battlegrounds-full</c>,
/// <c>-standard-full</c>, <c>-data</c> (Settings, the "Game client" card), <c>-overlay</c> (Settings, Overlay at the
/// Arena switch); overlay: <c>overlay-nomemory-lobby</c> (the lobby panel with the ratings on and no own rating, 2x crop
/// <c>-lobby-panel</c>) and <c>overlay-nomemory-session</c> (the hero pick). The flags and settings are put back.
/// </summary>
public partial class App
{
    private async Task RenderNoGameMemoryAsync(string folder)
    {
        var kept = (_settings.ShowBgOpponentMmr, _settings.BgHubTab, _settings.BgLobbyCollapsed, _settings.ShowBgHub, _settings.ShowBgLobbyPanel);
        var supported = (_mainViewModel.GameMemorySupported, _overlayViewModel.GameMemorySupported);
        _mainViewModel.GameMemorySupported = false;
        _overlayViewModel.GameMemorySupported = false;
        try
        {
            _main.ShowPage("Overview");
            await Task.Delay(2500);
            _main.UpdateLayout();
            Save(_main, Path.Combine(folder, "main-nomemory-overview.png"));

            _main.ShowPage("Battlegrounds");
            await Task.Delay(2500);
            _main.UpdateLayout();
            SaveFull(_main.PageBattlegrounds.BgStats, Path.Combine(folder, "main-nomemory-battlegrounds-full.png"));

            _main.ShowPage("Standard");
            await Task.Delay(2500);
            _main.UpdateLayout();
            if (_main.PageConstructed.Content is ScrollViewer { Content: FrameworkElement constructed })
            {
                SaveFull(constructed, Path.Combine(folder, "main-nomemory-standard-full.png"));
            }

            _main.ShowPage("Settings");
            _main.ShowSettingsTab("Data");
            await SettingIntoView("GameClientCard");
            Save(_main, Path.Combine(folder, "main-nomemory-data.png"));

            _main.ShowSettingsTab("Overlay");
            await Task.Delay(800);
            if (Named<ToggleButton>(_main, "MorePanelsToggle") is { } more)
            {
                more.IsChecked = true;
            }

            await SettingIntoView("ArenaPicksUnsupportedNote");
            Save(_main, Path.Combine(folder, "main-nomemory-overlay.png"));
            _main.ShowSettingsTab("General");

            (_settings.ShowBgHub, _settings.ShowBgLobbyPanel, _settings.BgHubTab, _settings.BgLobbyCollapsed, _settings.ShowBgOpponentMmr) = (true, true, string.Empty, false, true);
            // No rating anywhere: none is read on such a system, so the session has no start or "now" either.
            var lobby = BgHubScenes.Lobby(_cards, mmr: true);
            lobby = lobby with { Rating = null, Session = lobby.Session with { StartRating = null, CurrentRating = null } };
            ShowBgMoment(lobby, 1920);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-nomemory-lobby.png"), 1920, 1080, 0);
            SaveHubPart("LobbyCard", folder, "overlay-nomemory-lobby-panel.png");

            ShowBgMoment(lobby with { Battlegrounds = lobby.Battlegrounds! with { IsHeroSelection = true } }, 1920);
            await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-nomemory-session.png"), 1920, 1080, 0);
        }
        catch (IOException ex)
        {
            Diag.Error("Render of the system without client reading failed", ex);
        }
        finally
        {
            (_settings.ShowBgOpponentMmr, _settings.BgHubTab, _settings.BgLobbyCollapsed, _settings.ShowBgHub, _settings.ShowBgLobbyPanel) = kept;
            (_mainViewModel.GameMemorySupported, _overlayViewModel.GameMemorySupported) = supported;
            _overlayViewModel.Update(LiveSnapshot.Empty, _cards, _settings, null);
        }
    }

    /// <summary>Brings the named element of the shown Settings tab into view and lays the window out.</summary>
    private async Task SettingIntoView(string name)
    {
        await Task.Delay(800);
        _main.UpdateLayout();
        if (Named<FrameworkElement>(_main, name) is { } element)
        {
            element.BringIntoView();
            await Task.Delay(300);
            _main.UpdateLayout();
        }
    }
}
