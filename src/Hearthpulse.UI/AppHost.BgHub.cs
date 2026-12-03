using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI;

/// <summary>
/// The Battlegrounds hub ("bg-hub"): its tab and fold are saved with the settings, and its "Lobby" tab lists the player's
/// latest games, read from the history off the UI thread at start and shortly after the history changes.
/// </summary>
public sealed partial class AppHost
{
    /// <summary>Games read for the hub: enough for its five of either mode when Solo and Duos alternate.</summary>
    private const int HubGamesRead = 40;

    /// <summary>Called once by the desktop host when it opens the overlay.</summary>
    public void FollowBgHub()
    {
        Overlay.BgHubChanged += OnSettingsChanged;
        var debounce = Debounce.Timer(TimeSpan.FromMilliseconds(600), () => RefreshHubGamesAsync().Forget("Battlegrounds hub games"));
        History.Changed += () => Dispatcher.UIThread.Post(() => debounce.Kick());
        RefreshHubGamesAsync().Forget("Battlegrounds hub games");
    }

    private async Task RefreshHubGamesAsync() =>
        Overlay.SetRecentBattlegrounds(await Task.Run(() => History.Recent(HubGamesRead, "Battlegrounds")));
}