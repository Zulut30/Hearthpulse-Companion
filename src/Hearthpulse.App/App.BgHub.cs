using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;

namespace Hearthpulse.App;

/// <summary>
/// The Battlegrounds hub ("bg-hub"): its tab and fold are saved with the settings, and its "Lobby" tab lists the player's
/// latest games, read from the history off the UI thread at start and shortly after the history changes.
/// </summary>
public partial class App
{
    /// <summary>Games read for the hub: enough for its five of either mode when Solo and Duos alternate.</summary>
    private const int HubGamesRead = 40;

    private void FollowBgHub()
    {
        _overlayViewModel.BgHubChanged += OnSettingsChanged;
        var debounce = Debounce.Timer(TimeSpan.FromMilliseconds(600), () => RefreshHubGamesAsync().Forget("Battlegrounds hub games"));
        _history.Changed += () => _ = Dispatcher.BeginInvoke(() => debounce.Kick());
        RefreshHubGamesAsync().Forget("Battlegrounds hub games");
    }

    private async Task RefreshHubGamesAsync() =>
        _overlayViewModel.SetRecentBattlegrounds(await Task.Run(() => _history.Recent(HubGamesRead, "Battlegrounds")));
}