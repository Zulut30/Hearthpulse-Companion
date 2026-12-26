#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Tracking;
using Hearthpulse.Core.Tracking.Counters;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>Battlegrounds counters: tokens in the table's bottom left corner (Blood Gem, Tavern spells, Eternal Knight...).</summary>
public sealed partial class OverlayViewModel
{
    private bool _showBgCounters;
    private IReadOnlyList<CounterChip> _bgCounters = [];
    private string? _expandedBgCounter;
    private CounterChip? _bgCounterOpen;
    private RelayCommand? _toggleBgCounter;
    private RelayCommand? _hideBgCounter;
    private BattlegroundsView? _bgCounterView;
    private AppSettings? _bgCounterSettings;

    public bool ShowBgCounters { get => _showBgCounters; private set => Set(ref _showBgCounters, value); }

    public IReadOnlyList<CounterChip> BgCounters { get => _bgCounters; private set => Set(ref _bgCounters, value); }

    /// <summary>The counter under the mouse or opened by a click, for the card over the tokens; null when none is open.</summary>
    public CounterChip? BgCounterOpen { get => _bgCounterOpen; private set => Set(ref _bgCounterOpen, value); }

    /// <summary>Click a counter: show or hide what it counted on the card over the tokens.</summary>
    public RelayCommand ToggleBgCounter => _toggleBgCounter ??= new RelayCommand(p =>
    {
        _expandedBgCounter = p is string id && id != _expandedBgCounter ? id : null;
        RebuildBgCounters();
    });

    /// <summary>The cross on a counter: its mode becomes Off (Settings, Counters and mulligan brings it back).</summary>
    public RelayCommand HideBgCounter => _hideBgCounter ??= new RelayCommand(p =>
    {
        if (p is string id)
        {
            CounterModeRequested?.Invoke(id, CounterMode.Off);
        }
    });

    private void UpdateBgCounters(BattlegroundsView? view, AppSettings settings)
    {
        _bgCounterView = view;
        _bgCounterSettings = settings;
        RebuildBgCounters();
    }

    private void RebuildBgCounters()
    {
        var settings = _bgCounterSettings;
        var view = _bgCounterView;
        if (settings is null || !settings.ShowCounters || view is null || view.IsHeroSelection)
        {
            ShowBgCounters = false;
            return;
        }

        var shown = view.Counters.Where(c => Counters.ModeOf(settings.CounterModes, c.Id) switch
        {
            CounterMode.Always => true,
            CounterMode.Auto => c.Relevant,
            _ => false,
        }).ToList();

        BgCounters = CounterChip.WithTitles(shown.Select(c => CounterChip.From(c, IsOpen(c.Id, _expandedBgCounter))).ToList());
        BgCounterOpen = BgCounters.FirstOrDefault(c => c.Expanded);
        ShowBgCounters = BgCounters.Count > 0;
    }
}
