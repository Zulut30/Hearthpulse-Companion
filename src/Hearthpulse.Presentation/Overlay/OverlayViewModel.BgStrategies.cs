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
/// marks the pinned strategies' minions (<see cref="UpdateBgShop"/>). A press on a strategy opens it in place, one at a
/// time, for the rest of the session.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>The most core cards a row shows; the tooltip names them all.</summary>
    internal const int StrategyCardsShown = 3;

    private IReadOnlyList<StrategyGroup> _strategyGroups = [];
    private string _strategiesNote = string.Empty;
    private string _strategiesSource = string.Empty;
    private bool _hasStrategies;
    private IReadOnlyList<string> _pinnedStrategies = [];
    private AppSettings? _strategySettings;
    private BattlegroundsView? _strategyView;
    private RelayCommand? _toggleStrategyPin;
    private RelayCommand? _toggleStrategyDetails;
    private string? _openStrategy;

    /// <summary>The player pinned or unpinned a strategy: the pins are in the settings, which the host saves.</summary>
    public event Action? StrategyPinChanged;

    /// <summary>The pinned group first, then one group per tier letter, best first.</summary>
    public IReadOnlyList<StrategyGroup> StrategyGroups { get => _strategyGroups; private set => Set(ref _strategyGroups, value); }

    /// <summary>The list has a strategy to show; else <see cref="StrategiesNote"/> says why it is empty.</summary>
    public bool HasStrategies { get => _hasStrategies; private set => Set(ref _hasStrategies, value); }

    /// <summary>How many strategies this lobby cannot build and were left out, or why the list is empty and what to do.</summary>
    public string StrategiesNote { get => _strategiesNote; private set => Set(ref _strategiesNote, value); }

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

    /// <summary>Opens the whole strategy whose id is the parameter under its line, or closes it; another open one closes.</summary>
    public RelayCommand ToggleStrategyDetails => _toggleStrategyDetails ??= new RelayCommand(p =>
    {
        if (p is string id)
        {
            _openStrategy = _openStrategy == id ? null : id;
            RebuildStrategies();
        }
    });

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
        var open = _openStrategy;
        Replace(nameof(StrategyGroups), all, s => $"{string.Join(',', pinned)}{lobbyKnown}{open}{s.Id}{s.Name}{s.Tier}{s.Blocked}{s.Placement:0.000}{string.Join(',', s.CoreCardIds)}{string.Join(',', s.AddonCardIds)}", () =>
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
    }

    private StrategyRow Row(BgStrategy strategy, bool pinned)
    {
        var core = strategy.CoreCardIds.Select(id => new StrategyCard(id, _cards.NameOf(id), Loc.T("Overlay.Strategies.CoreCard"))).ToList();
        var addons = strategy.AddonCardIds.Select(id => new StrategyCard(id, _cards.NameOf(id), Loc.T("Overlay.Strategies.AddonCard"))).ToList();
        var difficulty = strategy.Difficulty switch
        {
            "easy" => Loc.T("Overlay.Strategies.Easy"),
            "medium" => Loc.T("Overlay.Strategies.Medium"),
            "hard" => Loc.T("Overlay.Strategies.Hard"),
            _ => string.Empty,
        };
        var place = strategy.Placement is { } p ? Loc.F("Overlay.Strategies.Place", p.ToString("0.00", CultureInfo.CurrentCulture)) : string.Empty;
        var blocked = !pinned ? string.Empty : strategy.Blocked switch
        {
            BgStrategyBlock.Tribes => Loc.T("Overlay.Strategies.BlockedTribes"),
            BgStrategyBlock.Pool => Loc.T("Overlay.Strategies.BlockedPool"),
            _ => string.Empty,
        };
        var tribes = strategy.Tribes.Where(t => BgIconSet.Tribe(t) is not null).ToList();
        var tribeNames = string.Join(", ", tribes.Select(t => BgIconSet.Name("tribe", t)).Where(n => n.Length > 0));
        var when = strategy.WhenToCommit is { Length: > 0 } w ? Loc.F("Overlay.Strategies.When", w) : string.Empty;
        var terms = BgStrategyNames.TermsIn(strategy.Name).Select(t => Loc.T("Overlay.Strategies.Term." + t)).ToList();
        var expanded = _openStrategy == strategy.Id;
        var tip = new[]
        {
            strategy.Name,
            string.Join(" · ", new[] { difficulty, place }.Where(t => t.Length > 0)),
            when,
            strategy.Tip ?? string.Empty,
            string.Join('\n', terms),
            core.Count > 0 ? Loc.F("Overlay.Strategies.Core", string.Join(", ", core.Select(c => c.Name))) : string.Empty,
            addons.Count > 0 ? Loc.F("Overlay.Strategies.Addons", string.Join(", ", addons.Select(c => c.Name))) : string.Empty,
            pinned ? Loc.T("Overlay.Strategies.PinnedTip") : string.Empty,
            Loc.T("Overlay.Strategies.OpenHint"),
        };
        return new StrategyRow(strategy.Id, strategy.Tier, strategy.Name, [.. core.Take(StrategyCardsShown)], pinned, blocked)
        {
            Tip = expanded ? null : string.Join('\n', tip.Where(t => t.Length > 0)),
            PinTip = Loc.F(pinned ? "Overlay.Strategies.Unpin" : "Overlay.Strategies.Pin", strategy.Name),
            Tribes = tribes.Count > 0 ? tribes : [BgIconSet.Mixed],
            Expanded = expanded,
            ToggleName = Loc.F(expanded ? "Overlay.Strategies.Close" : "Overlay.Strategies.Open", strategy.Name),
            Summary = string.Join(" · ", new[] { difficulty, place, tribeNames }.Where(t => t.Length > 0)),
            Description = strategy.Tip ?? string.Empty,
            When = when,
            Terms = terms,
            CoreCards = core,
            AddonCards = addons,
        };
    }
}
