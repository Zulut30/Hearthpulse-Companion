using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The minion pool, the hub's "Tiers" tab ("bg-hub"): the bar's "Pool" button opens the hub on it (for the rest of the
/// game even with the hub's setting off) and folds it again; a tier shows the lobby's minions of that tier. Which tier it
/// showed last is kept for the game only.
/// </summary>
public sealed partial class OverlayViewModel
{
    private bool _poolOpen;
    private string _poolEmptyText = string.Empty;
    private int _poolTier;
    private RelayCommand? _togglePool;

    /// <summary>The hub shows a tier's minions (open, on "Tiers"): the bar's "Pool" button is lit.</summary>
    public bool PoolOpen { get => _poolOpen; private set => Set(ref _poolOpen, value); }

    /// <summary>"No minions of this tribe on tier 7" when the chosen tribe has none on the tier on show; empty otherwise.</summary>
    public string PoolEmptyText { get => _poolEmptyText; private set => Set(ref _poolEmptyText, value); }

    /// <summary>
    /// The bar's "Pool" button: opens the hub on "Tiers" at the tier shown last in this game, else at the player's tavern
    /// tier; folds the hub when it already shows the pool.
    /// </summary>
    public RelayCommand TogglePool => _togglePool ??= new RelayCommand(_ =>
    {
        if (PoolOpen)
        {
            ToggleHub.Execute(null);
            return;
        }

        _hubOpenedByPool = true;
        ShowBgHub = _bg is { IsHeroSelection: false };
        if (SelectedTier == 0)
        {
            SelectTier.Execute(_poolTier > 0 ? _poolTier : Math.Max(1, _bg?.TechLevel ?? 1));
        }

        OpenHub(HubTiers);
    });

    /// <summary>After the tier, the tribe on show or the hub's tab changed: the button and the hint follow.</summary>
    private void RefreshPool()
    {
        if (SelectedTier > 0)
        {
            _poolTier = SelectedTier;
        }

        PoolOpen = SelectedTier > 0 && ShowBgHub && !HubCollapsed && HubTab == HubTiers;
        HubTierHint = SelectedTier == 0 ? Loc.T("Overlay.BgHub.PickTier") : string.Empty;
    }

    /// <summary>
    /// Every snapshot: a new game (or none) clears the pool and forgets its tier; then the hub, the bar's tribes and the
    /// Timewarped cards.
    /// </summary>
    private void UpdateBgPools(BattlegroundsView? view, BattlegroundsView? overlayView, LiveSnapshot snapshot, AppSettings settings)
    {
        if (view is null or { IsHeroSelection: true })
        {
            _poolTier = 0;
            _selectedTribe = string.Empty;
            if (SelectedTier > 0)
            {
                CloseBrowser.Execute(null);
            }
        }

        UpdateBgHub(overlayView, snapshot, settings);
        RefreshPool();
        UpdateBarTribes(view);
        UpdateTimewarpPool(overlayView, settings);
    }
}
