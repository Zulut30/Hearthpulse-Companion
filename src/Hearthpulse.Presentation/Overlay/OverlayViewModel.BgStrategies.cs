using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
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
/// The strategy tier list of the Battlegrounds hub (<c>BgStrategiesPanel</c>): the comps this lobby can build, by tier,
/// with the pinned ones on top. A pin stays in the settings across games and restarts until unpinned; the tavern row
/// marks the pinned strategies' minions (<see cref="UpdateBgShop"/>). A press on a strategy opens its page in place of
/// the list (<see cref="StrategyPage"/>); "All strategies", folding the tab or the strategy leaving the list brings the
/// list back.
/// </summary>
public sealed partial class OverlayViewModel
{
    private IReadOnlyList<StrategyGroup> _strategyGroups = [];
    private StrategyPage? _strategyPage;
    private string _strategiesNote = string.Empty;
    private string _strategiesSource = string.Empty;
    private bool _hasStrategies;
    private IReadOnlyList<string> _pinnedStrategies = [];
    private AppSettings? _strategySettings;
    private BattlegroundsView? _strategyView;
    private RelayCommand? _toggleStrategyPin;
    private RelayCommand? _openStrategy;
    private RelayCommand? _closeStrategy;
    private string? _openStrategyId;
    private bool _watchesStrategiesTab;

    /// <summary>The player pinned or unpinned a strategy: the pins are in the settings, which the host saves.</summary>
    public event Action? StrategyPinChanged;

    /// <summary>The pinned group first, then one group per tier letter, best first.</summary>
    public IReadOnlyList<StrategyGroup> StrategyGroups { get => _strategyGroups; private set => Set(ref _strategyGroups, value); }

    /// <summary>The open strategy's page, shown in place of the list; null while the list shows.</summary>
    public StrategyPage? StrategyPage
    {
        get => _strategyPage;
        private set
        {
            if (Set(ref _strategyPage, value))
            {
                Raise(nameof(StrategyListShown));
                Raise(nameof(StrategiesNoteShown));
            }
        }
    }

    /// <summary>The list has a strategy to show; else <see cref="StrategiesNote"/> says why it is empty.</summary>
    public bool HasStrategies
    {
        get => _hasStrategies;
        private set
        {
            if (Set(ref _hasStrategies, value))
            {
                Raise(nameof(StrategyListShown));
            }
        }
    }

    /// <summary>The list shows: it has strategies and no page is open.</summary>
    public bool StrategyListShown => HasStrategies && StrategyPage is null;

    /// <summary>How many strategies this lobby cannot build and were left out, or why the list is empty and what to do.</summary>
    public string StrategiesNote
    {
        get => _strategiesNote;
        private set
        {
            if (Set(ref _strategiesNote, value))
            {
                Raise(nameof(StrategiesNoteShown));
            }
        }
    }

    /// <summary>The note shows: it is about the list, so not on a strategy's page.</summary>
    public bool StrategiesNoteShown => StrategiesNote.Length > 0 && StrategyPage is null;

    /// <summary>Where the strategies come from.</summary>
    public string StrategiesSource { get => _strategiesSource; private set => Set(ref _strategiesSource, value); }

    /// <summary>Pins the strategy whose id is the parameter, or unpins it; past two pins the oldest goes.</summary>
    public RelayCommand ToggleStrategyPin => _toggleStrategyPin ??= new RelayCommand(p =>
    {
        if (p is not string id || _strategySettings is not { } settings)
        {
            return;
        }

        settings.PinnedBgStrategies = BgStrategies.TogglePin(settings.PinnedBgStrategies, id, AppSettings.MaxPinnedBgStrategies);
        _pinnedStrategies = [.. settings.PinnedBgStrategies];
        RebuildStrategies();
        StrategyPinChanged?.Invoke();
    });

    /// <summary>Opens the page of the strategy whose id is the parameter in place of the list.</summary>
    public RelayCommand OpenStrategy => _openStrategy ??= new RelayCommand(p =>
    {
        if (p is string id)
        {
            WatchStrategiesTab();
            _openStrategyId = id;
            RebuildStrategyPage();
        }
    });

    /// <summary>"All strategies": closes the page, the list shows again where it was.</summary>
    public RelayCommand CloseStrategy => _closeStrategy ??= new RelayCommand(_ => CloseStrategyPage());

    private void UpdateBgStrategies(BattlegroundsView? view, AppSettings settings)
    {
        _strategySettings = settings;
        _strategyView = view;
        _pinnedStrategies = [.. settings.PinnedBgStrategies];
        RebuildStrategies();
    }

    private void RebuildStrategies()
    {
        var all = _strategyView?.Strategies ?? [];
        var pinned = _pinnedStrategies;
        var lobbyKnown = _strategyView is { Races.Count: >= 4 };
        // The open page is not in the fingerprint: opening one hides the list without rebuilding it, so it comes back
        // scrolled where it was.
        Replace(nameof(StrategyGroups), all, s => $"{string.Join(',', pinned)}{lobbyKnown}{StrategyPrint(s)}", () =>
        {
            var groups = new List<StrategyGroup>();
            var pinnedRows = pinned.Select(id => all.FirstOrDefault(s => s.Id == id)).OfType<BgStrategy>().Select(s => Row(s, true)).ToList();
            if (pinnedRows.Count > 0)
            {
                groups.Add(new StrategyGroup(string.Empty, Loc.T("Overlay.Strategies.Pinned"), true, pinnedRows));
            }

            var buildable = all.Where(s => s.Blocked == BgStrategyBlock.None && !pinned.Contains(s.Id)).ToList();
            foreach (var tier in buildable.GroupBy(s => s.Tier))
            {
                groups.Add(new StrategyGroup(
                    tier.Key,
                    tier.Key.Length > 0 ? Loc.F("Overlay.Strategies.Tier", tier.Key) : Loc.T("Overlay.Strategies.NoTier"),
                    false,
                    [.. tier.Select(s => Row(s, false))]));
            }

            StrategyGroups = groups;
            HasStrategies = groups.Count > 0;
            var hidden = all.Count(s => s.Blocked != BgStrategyBlock.None && !pinned.Contains(s.Id));
            StrategiesNote = all.Count == 0 ? string.Empty
                : buildable.Count == 0 && pinnedRows.Count == 0 ? Loc.T("Overlay.Strategies.NoneInLobby")
                : hidden > 0 ? Loc.P("Overlay.Strategies.Hidden", hidden)
                : !lobbyKnown ? Loc.T("Overlay.Strategies.LobbyUnknown")
                : string.Empty;
            StrategiesSource = all.Count == 0 ? string.Empty
                : all.All(s => s.Placement is null) ? Loc.T("Overlay.Source.External")
                : all.All(s => s.Placement is not null) ? Loc.T("Overlay.Source.Pool")
                : Loc.T("Overlay.Source.External") + " · " + Loc.T("Overlay.Source.Pool");
        });
        if (all.Count == 0)
        {
            // Outside the fingerprint, which is the same for every empty list. The advisor sets the source line once the
            // meta has loaded: then an empty list in Duos is the mode (the site's comps are solo numbers); anything else
            // is a list that did not load.
            StrategiesNote = Loc.T(_strategyView is { IsDuos: true, MetaSource: not null } ? "Overlay.Strategies.SoloOnly" : "Overlay.Strategies.NotLoaded");
        }

        RebuildStrategyPage();
    }

    /// <summary>
    /// The open strategy's page, rebuilt only when it changed. A strategy no longer on the list (a new lobby, new data, a
    /// blocked one unpinned) closes it.
    /// </summary>
    private void RebuildStrategyPage()
    {
        var strategy = _openStrategyId is { } id ? _strategyView?.Strategies.FirstOrDefault(s => s.Id == id) : null;
        var pinned = strategy is not null && _pinnedStrategies.Contains(strategy.Id);
        if (strategy is null || (!pinned && strategy.Blocked != BgStrategyBlock.None))
        {
            _openStrategyId = null;
            _fingerprints.Remove(nameof(StrategyPage));
            StrategyPage = null;
            return;
        }

        // The locale too: card names and tiers come from the card data, which follows the language a snapshot later.
        var print = $"{pinned}{StrategyPrint(strategy)}{strategy.Difficulty}{strategy.WhenToCommit}{strategy.Tip}{_locale}";
        if (_fingerprints.GetValueOrDefault(nameof(StrategyPage)) == print)
        {
            return;
        }

        _fingerprints[nameof(StrategyPage)] = print;
        StrategyPage = Page(strategy, pinned);
    }

    private void CloseStrategyPage()
    {
        _openStrategyId = null;
        RebuildStrategyPage();
    }

    /// <summary>Folding the "Strategies" tab, or opening another, closes the page: the tab opens on the list again.</summary>
    private void WatchStrategiesTab()
    {
        if (_watchesStrategiesTab)
        {
            return;
        }

        _watchesStrategiesTab = true;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HubOnStrategies) && !HubOnStrategies && _openStrategyId is not null)
            {
                CloseStrategyPage();
            }
        };
    }

    private static string StrategyPrint(BgStrategy s) =>
        $"{s.Id}{s.Name}{s.Tier}{s.Blocked}{s.Placement:0.000}{string.Join(',', s.CoreCardIds)}/{string.Join(',', s.AddonCardIds)}";

    private StrategyRow Row(BgStrategy strategy, bool pinned)
    {
        var blocked = !pinned ? string.Empty : strategy.Blocked switch
        {
            BgStrategyBlock.Tribes => Loc.T("Overlay.Strategies.BlockedTribes"),
            BgStrategyBlock.Pool => Loc.T("Overlay.Strategies.BlockedPool"),
            _ => string.Empty,
        };
        var tribes = strategy.Tribes.Where(t => BgIconSet.Tribe(t) is not null).ToList();
        var name = Typeset(strategy.Name);
        return new StrategyRow(strategy.Id, strategy.Tier, name, pinned, blocked)
        {
            Tribes = tribes.Count > 0 ? tribes : [BgIconSet.Mixed],
            OpenName = Loc.F("Overlay.Strategies.Open", name),
            PinTip = Loc.F(pinned ? "Overlay.Strategies.Unpin" : "Overlay.Strategies.Pin", name),
        };
    }

    // The source joins a title's parts with a hyphen ("Звери - Призыв"); the dash between words reads as one.
    private static string Typeset(string title) => title.Replace(" - ", " — ", StringComparison.Ordinal);

    private StrategyPage Page(BgStrategy strategy, bool pinned)
    {
        var difficulty = strategy.Difficulty switch
        {
            "easy" => Loc.T("Overlay.Strategies.Easy"),
            "medium" => Loc.T("Overlay.Strategies.Medium"),
            "hard" => Loc.T("Overlay.Strategies.Hard"),
            _ => string.Empty,
        };
        var place = strategy.Placement is { } p ? Loc.F("Overlay.Strategies.Place", p.ToString("0.00", CultureInfo.CurrentCulture)) : string.Empty;
        var cards = strategy.CoreCardIds.Select(id => PageCard(id, true))
            .Concat(strategy.AddonCardIds.Select(id => PageCard(id, false)))
            .DistinctBy(c => c.CardId, StringComparer.Ordinal)
            .ToList();
        // Role labels only tell core and support apart; a page of one role (a HSReplay strategy: core only) has none.
        var bothRoles = cards.Exists(c => c.Core) && cards.Exists(c => !c.Core);
        var tiers = cards
            .Select(c => bothRoles ? c with { Tag = Loc.T(c.Core ? "Overlay.Strategies.Tag.Core" : "Overlay.Strategies.Tag.Support") } : c)
            .GroupBy(c => c.Tier)
            .OrderBy(g => g.Key > 0 ? g.Key : int.MaxValue)
            .Select((g, i) => new StrategyCardTier(
                g.Key,
                g.Key > 0 ? Loc.F("Overlay.Browser.Title", g.Key) : Loc.T("Overlay.Strategies.TierUnknown"),
                i == 0,
                [.. g.OrderByDescending(c => c.Core).ThenBy(c => c.Name, StringComparer.CurrentCulture)]))
            .ToList();
        return new StrategyPage(Row(strategy, pinned))
        {
            Facts = string.Join(" · ", new[] { difficulty, place }.Where(t => t.Length > 0)),
            Description = strategy.Tip?.Trim() ?? string.Empty,
            When = strategy.WhenToCommit?.Trim() ?? string.Empty,
            CardTiers = tiers,
            Terms = [.. BgStrategyNames.TermsIn(strategy.Name).Select(t => Loc.T("Overlay.Strategies.Term." + t))],
        };
    }

    private StrategyCard PageCard(string id, bool core) =>
        new(id, _cards.NameOf(id), Loc.T(core ? "Overlay.Strategies.CoreCard" : "Overlay.Strategies.AddonCard"))
        {
            Tier = _cards.Get(id) is { TechLevel: var tier } && BgIconSet.IsTier(tier) ? tier : 0,
            Core = core,
        };
}
