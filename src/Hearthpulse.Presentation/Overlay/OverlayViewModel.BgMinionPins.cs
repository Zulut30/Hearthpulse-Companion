using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;

#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// Minions pinned in the hub's Library (<see cref="AppSettings.PinnedBgMinions"/>): listed on top of the Library whatever
/// the tier on show, and marked in the tavern when Bob offers one (<see cref="UpdateBgShop"/>). A pin stays in the settings
/// across games and restarts until unpinned.
/// </summary>
public sealed partial class OverlayViewModel
{
    private IReadOnlyList<string> _pinnedMinions = [];
    private AppSettings? _pinSettings;
    private RelayCommand? _toggleMinionPin;

    /// <summary>Pins the minion whose card id is the parameter, or unpins it; past the limit the oldest pin goes.</summary>
    public RelayCommand ToggleMinionPin => _toggleMinionPin ??= new RelayCommand(p =>
    {
        if (p is not string { Length: > 0 } id || _pinSettings is not { } settings)
        {
            return;
        }

        settings.PinnedBgMinions = BgStrategies.TogglePin(settings.PinnedBgMinions, id, AppSettings.MaxPinnedBgMinions);
        _pinnedMinions = [.. settings.PinnedBgMinions];
        RebuildBrowser();
        if (_bg is { } bg)
        {
            UpdateBgShop(bg, ShowBestBadges, $"{_pickHints}");
        }

        BgHubChanged?.Invoke();
    });

    /// <summary>Every snapshot: the pins from the settings; the Library follows when they changed elsewhere.</summary>
    private void UpdateMinionPins(AppSettings settings)
    {
        _pinSettings = settings;
        if (_pinnedMinions.SequenceEqual(settings.PinnedBgMinions, StringComparer.Ordinal))
        {
            return;
        }

        _pinnedMinions = [.. settings.PinnedBgMinions];
        RebuildBrowser();
    }
}
