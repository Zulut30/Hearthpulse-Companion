using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The minion pool ("bg-minion-pool"): its own panel, opened by the bar's "Pool" button or a tier, closed by the button,
/// the tier on show again, its close button or the end of the game. Which tier it showed last is kept for the game only.
/// </summary>
public sealed partial class OverlayViewModel
{
    private bool _poolOpen;
    private bool _showMinionPool;
    private string _poolEmptyText = string.Empty;
    private int _poolTier;
    private RelayCommand? _togglePool;

    /// <summary>A tier is on show in the minion pool: the bar's "Pool" button is lit.</summary>
    public bool PoolOpen { get => _poolOpen; private set => Set(ref _poolOpen, value); }

    /// <summary>The minion pool's panel shows: it is open and the bar it opens from is shown.</summary>
    public bool ShowMinionPool { get => _showMinionPool; private set => Set(ref _showMinionPool, value); }

    /// <summary>"No minions of this tribe on tier 7" when the chosen tribe has none on the tier on show; empty otherwise.</summary>
    public string PoolEmptyText { get => _poolEmptyText; private set => Set(ref _poolEmptyText, value); }

    /// <summary>
    /// The bar's "Pool" button: opens the minion pool at the tier shown last in this game, else at the player's tavern
    /// tier; closes it when it is open.
    /// </summary>
    public RelayCommand TogglePool => _togglePool ??= new RelayCommand(_ =>
    {
        if (SelectedTier > 0)
        {
            CloseBrowser.Execute(null);
            return;
        }

        SelectTier.Execute(_poolTier > 0 ? _poolTier : Math.Max(1, _bg?.TechLevel ?? 1));
    });

    /// <summary>After the tier or the tribe on show changed: the button, the panel and the chips follow.</summary>
    private void RefreshPool()
    {
        if (SelectedTier > 0)
        {
            _poolTier = SelectedTier;
        }

        PoolOpen = SelectedTier > 0;
        ShowMinionPool = PoolOpen && ShowBattlegrounds;
    }

    /// <summary>
    /// Every snapshot: a new game (or none) closes the pool and forgets its tier; then the bar's tribes and the
    /// Timewarped cards.
    /// </summary>
    private void UpdateBgPools(BattlegroundsView? view, BattlegroundsView? overlayView, AppSettings settings)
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

        RefreshPool();
        UpdateBarTribes(view);
        UpdateTimewarpPool(overlayView, settings);
    }
}
