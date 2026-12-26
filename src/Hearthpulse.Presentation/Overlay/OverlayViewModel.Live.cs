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

/// <summary>Constructed extras: the counters panel (the mulligan panel is in OverlayViewModel.Mulligan.cs).</summary>
public sealed partial class OverlayViewModel
{
    private bool _showCounters;
    private bool _showOpponentCounters;
    private CounterChip? _counterOpen;
    private CounterChip? _opponentCounterOpen;
    private SyncList<CounterChip> _myCounters = new();
    private SyncList<CounterChip> _opponentCounters = new();
    private string? _expandedCounter;
    private string? _hoveredCounter;
    private RelayCommand? _toggleCounter;
    private RelayCommand? _hideCounter;
    private ConstructedView? _liveView;
    private AppSettings? _liveSettings;

    /// <summary>The player hid a counter from the overlay (its mode becomes Off; Settings → Counters brings it back).</summary>
    public event Action<string, CounterMode>? CounterModeRequested;

    public bool ShowCounters { get => _showCounters; private set => Set(ref _showCounters, value); }

    /// <summary>The opponent's counters stand on a panel of their own, beside the opponent's hero.</summary>
    public bool ShowOpponentCounters { get => _showOpponentCounters; private set => Set(ref _showOpponentCounters, value); }

    public IReadOnlyList<CounterChip> MyCounters => _myCounters;

    public IReadOnlyList<CounterChip> OpponentCounters => _opponentCounters;

    /// <summary>The player's counter under the mouse or opened by a click, for the card beside the tokens; null when none is open.</summary>
    public CounterChip? CounterOpen { get => _counterOpen; private set => Set(ref _counterOpen, value); }

    /// <inheritdoc cref="CounterOpen"/>
    public CounterChip? OpponentCounterOpen { get => _opponentCounterOpen; private set => Set(ref _opponentCounterOpen, value); }

    /// <summary>Click a counter: show or hide what it counted on the card beside the tokens.</summary>
    public RelayCommand ToggleCounter => _toggleCounter ??= new RelayCommand(p =>
    {
        _expandedCounter = p is string id && id != _expandedCounter ? id : null;
        RebuildCounters();
    });

    /// <summary>The counter the mouse rests on (null: none): its card opens for as long, whichever list it is in.</summary>
    public void HoverCounter(string? id)
    {
        if (id == _hoveredCounter)
        {
            return;
        }

        _hoveredCounter = id;
        RebuildCounters();
        RebuildBgCounters();
    }

    /// <summary>A counter's card is open: the one under the mouse, else the one a click opened.</summary>
    private bool IsOpen(string id, string? clicked) => id == (_hoveredCounter ?? clicked);

    public RelayCommand HideCounter => _hideCounter ??= new RelayCommand(p =>
    {
        if (p is string id)
        {
            CounterModeRequested?.Invoke(id, CounterMode.Off);
        }
    });

    private void UpdateLive(ConstructedView? view, AppSettings settings)
    {
        _liveView = view;
        _liveSettings = settings;
        RebuildCounters();

        UpdateMulligan(view?.Mulligan, settings);
    }

    private void RebuildCounters()
    {
        var settings = _liveSettings;
        var counters = _liveView?.Counters ?? [];
        if (settings is null || !settings.ShowCounters || counters.Count == 0)
        {
            ShowCounters = ShowOpponentCounters = false;
            return;
        }

        // Auto waits for the first count: a chip reading 0 (or 0/4, +0/+0) says nothing (O-11). Always shows the zero too.
        var shown = counters.Where(c => Counters.ModeOf(settings.CounterModes, c.Id) switch
        {
            CounterMode.Always => true,
            CounterMode.Auto => c.Relevant && !c.NothingCounted,
            _ => false,
        }).ToList();

        var opponents = settings.ShowOpponentCounters ? shown.Where(c => c.Opponent) : [];
        Sync(ref _myCounters, nameof(MyCounters), CounterChip.WithTitles(shown.Where(c => !c.Opponent).Select(Chip).ToList()));
        Sync(ref _opponentCounters, nameof(OpponentCounters), CounterChip.WithTitles(opponents.Select(Chip).ToList()));
        CounterOpen = MyCounters.FirstOrDefault(c => c.Expanded);
        OpponentCounterOpen = OpponentCounters.FirstOrDefault(c => c.Expanded);
        ShowCounters = MyCounters.Count > 0;
        ShowOpponentCounters = OpponentCounters.Count > 0;
    }

    private CounterChip Chip(CounterView c) => CounterChip.From(c, IsOpen(c.Id, _expandedCounter));
}
