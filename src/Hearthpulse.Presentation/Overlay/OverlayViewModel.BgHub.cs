using System.Globalization;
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
/// The Battlegrounds tab strip at the screen's top edge ("bg-hub", task 2026-12-04 after HSReplay): the turn, then the tabs
/// "Library" (the lobby's minions of a tavern tier), "Strategies" and, while the mode has them, "Timewarped cards". A tab
/// drops its panel under the strip and folds it again; one is open at a time, none by default. The open tab is kept in
/// <see cref="AppSettings.BgHubTab"/>.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>The hub's tabs, as <see cref="AppSettings.BgHubTab"/> stores them.</summary>
    public const string HubLibrary = "Library";
    public const string HubStrategies = "Strategies";
    public const string HubTimewarp = "Timewarp";

    private bool _showBgHub;
    private string _hubTab = string.Empty;
    private string _hubTierHint = string.Empty;
    private string _hubTurnTip = string.Empty;
    private AppSettings? _hubSettings;
    private RelayCommand? _showHubTier;

    /// <summary>The player opened or folded a tab of the hub or the lobby panel: the choice is in the settings, which the host saves.</summary>
    public event Action? BgHubChanged;

    /// <summary>The strip shows: a Battlegrounds game past the hero pick, with its setting on.</summary>
    public bool ShowBgHub { get => _showBgHub; private set => Set(ref _showBgHub, value); }

    /// <summary>
    /// The tab whose panel is open (<see cref="HubLibrary"/>, <see cref="HubStrategies"/>, <see cref="HubTimewarp"/>), or
    /// empty while all are folded. A kept "Timewarp" in a game without Timewarped cards reads as folded.
    /// </summary>
    public string HubTab
    {
        get => _hubTab;
        private set
        {
            if (Set(ref _hubTab, value))
            {
                RaiseHubTabs();
            }
        }
    }

    /// <summary>A tab's panel is open under the strip.</summary>
    public bool HubOpen => HubOnLibrary || HubOnStrategies || HubOnTimewarp;

    /// <summary>The "Library" tab: checked opens its panel, unchecked folds it.</summary>
    public bool HubOnLibrary { get => HubTab == HubLibrary; set => SetHubTab(HubLibrary, value); }

    /// <summary>The "Strategies" tab (P2b's <c>BgStrategiesPanel</c>).</summary>
    public bool HubOnStrategies { get => HubTab == HubStrategies; set => SetHubTab(HubStrategies, value); }

    /// <summary>The "Timewarped cards" tab (<c>BgTimewarpPanel</c>); never open while the tab is hidden.</summary>
    public bool HubOnTimewarp { get => HubTab == HubTimewarp && ShowTimewarpPool; set => SetHubTab(HubTimewarp, value); }

    /// <summary>"Choose a tavern tier…" while the open "Library" has no tier on show; empty otherwise.</summary>
    public string HubTierHint { get => _hubTierHint; private set => Set(ref _hubTierHint, value); }

    /// <summary>"Turn 7": the strip's turn glyph and number in words, for its tooltip and UI Automation.</summary>
    public string HubTurnTip { get => _hubTurnTip; private set => Set(ref _hubTurnTip, value); }

    /// <summary>
    /// A tier shield of the "Library" tab (its number as parameter): adds the tier to the list or takes it off. The last
    /// tier on show stays, so the list always has one; <see cref="SelectTier"/> shows exactly one tier instead.
    /// </summary>
    public RelayCommand ShowHubTier => _showHubTier ??= new RelayCommand(p =>
    {
        var tier = Convert.ToInt32(p, CultureInfo.InvariantCulture);
        if (!SelectedTiers.Contains(tier))
        {
            SelectedTiers = [.. SelectedTiers.Append(tier).Order()];
        }
        else if (SelectedTiers.Count > 1)
        {
            SelectedTiers = [.. SelectedTiers.Where(t => t != tier)];
        }
        else
        {
            return;
        }

        RebuildTiers();
        RebuildBrowser();
        RefreshPool();
    });

    /// <summary>Every snapshot: whether the strip shows and its open tab from the settings (the tabs write it there).</summary>
    private void UpdateBgHub(BattlegroundsView? view, AppSettings settings)
    {
        _hubSettings = settings;
        HubTab = settings.BgHubTab is HubLibrary or HubStrategies or HubTimewarp ? settings.BgHubTab : string.Empty;

        ShowBgHub = view is { IsHeroSelection: false } && settings.ShowBgHub;
        HubTurnTip = Loc.F("Overlay.BgHub.TurnTip", Turn);
        if (view is not null)
        {
            ShowOwnTierIfNone();
        }
    }

    /// <summary>The tabs' states after the open tab or the Timewarped tab's presence changed.</summary>
    private void RaiseHubTabs()
    {
        Raise(nameof(HubOnLibrary));
        Raise(nameof(HubOnStrategies));
        Raise(nameof(HubOnTimewarp));
        Raise(nameof(HubOpen));
    }

    /// <summary>A tab turned on opens its panel (folding the other); the open tab turned off folds it. Kept in the settings.</summary>
    private void SetHubTab(string tab, bool on)
    {
        if (on)
        {
            OpenHub(tab);
        }
        else if (HubTab == tab)
        {
            HubTab = string.Empty;
            SaveHub();
        }
    }

    /// <summary>Opens <paramref name="tab"/>'s panel and keeps the choice.</summary>
    private void OpenHub(string tab)
    {
        HubTab = tab;
        SaveHub();
        ShowOwnTierIfNone();
        RefreshPool();
    }

    /// <summary>
    /// The open "Library" always has a tier on show: with none chosen it opens on the player's tavern tier.
    /// </summary>
    private void ShowOwnTierIfNone()
    {
        if (SelectedTiers.Count == 0 && ShowBgHub && HubOnLibrary && _bg is { IsHeroSelection: false } bg)
        {
            SelectedTiers = [Math.Max(1, bg.TechLevel)];
            RebuildTiers();
            RebuildBrowser();
        }
    }

    private void SaveHub()
    {
        if (_hubSettings is { } settings && settings.BgHubTab != HubTab)
        {
            settings.BgHubTab = HubTab;
            BgHubChanged?.Invoke();
        }
    }
}
