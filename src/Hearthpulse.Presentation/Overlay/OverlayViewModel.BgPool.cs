using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The minion pool, the hub's "Library" tab ("bg-hub"): a tier shows the lobby's minions of that tier. Which tier and
/// tribe it shows is kept for the game only.
/// </summary>
public sealed partial class OverlayViewModel
{
    private string _poolEmptyText = string.Empty;
    private bool _hubTimewarpShown;

    /// <summary>"No minions of this tribe on tier 7" when the chosen tribe has none on the tier on show; empty otherwise.</summary>
    public string PoolEmptyText { get => _poolEmptyText; private set => Set(ref _poolEmptyText, value); }

    /// <summary>After the tier on show changed: the hint follows.</summary>
    private void RefreshPool() => HubTierHint = SelectedTier == 0 ? Loc.T("Overlay.BgHub.PickTier") : string.Empty;

    /// <summary>
    /// Every snapshot: a new game (or none) clears the pool; then the hub, the lobby panel and the Timewarped cards, whose
    /// tab comes and goes with them.
    /// </summary>
    private void UpdateBgPools(BattlegroundsView? view, BattlegroundsView? overlayView, LiveSnapshot snapshot, AppSettings settings)
    {
        if (view is null or { IsHeroSelection: true })
        {
            _selectedTribe = string.Empty;
            if (SelectedTier > 0)
            {
                CloseBrowser.Execute(null);
            }
        }

        UpdateBgHub(overlayView, settings);
        UpdateBgLobby(overlayView, snapshot, settings);
        RefreshPool();
        UpdateTimewarpPool(overlayView, settings);
        if (_hubTimewarpShown != ShowTimewarpPool)
        {
            _hubTimewarpShown = ShowTimewarpPool;
            RaiseHubTabs();
        }
    }
}
