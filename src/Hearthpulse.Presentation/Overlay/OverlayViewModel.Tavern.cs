using Hearthpulse.Core.Cards;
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
/// The lobby's tribes: medallions on the tavern bar (this lobby's, and the season's tribes it lacks, as HSReplay puts
/// them on the left), and chips in the minion pool's head that filter it (one tribe at a time; the same chip again, or
/// "All tribes", shows every tribe).
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>Fewest pool minions of a tribe for it to be in this season's rotation: a tribe the pool keeps two of is not.</summary>
    internal const int SeasonTribeMinions = 5;

    private string _selectedTribe = string.Empty;
    private IReadOnlyList<TribeChip> _tribeChips = Array.Empty<TribeChip>();
    private IReadOnlyList<BarTribe> _barTribes = Array.Empty<BarTribe>();
    private IReadOnlyList<BarTribe> _missingTribes = Array.Empty<BarTribe>();
    private string _barTribesTip = string.Empty;
    private string _missingTribesTip = string.Empty;
    private string _browserTitle = string.Empty;
    private string _browserScope = string.Empty;
    private CardDb? _seasonCards;
    private IReadOnlyList<string> _seasonTribes = [];
    private RelayCommand? _selectTribe;

    public IReadOnlyList<TribeChip> TribeChips { get => _tribeChips; private set => Set(ref _tribeChips, value); }

    /// <summary>The bar's medallions of this lobby's tribes, in the game's order; empty while the lobby is read.</summary>
    public IReadOnlyList<BarTribe> BarTribes { get => _barTribes; private set => Set(ref _barTribes, value); }

    /// <summary>
    /// The season's tribes this lobby lacks (dimmed and struck through, left on the bar): the tribes with at least
    /// <see cref="SeasonTribeMinions"/> minions in the current pool, less the lobby's. Empty until the game tells the
    /// lobby: from the tribes seen in the tavern nothing can be ruled out.
    /// </summary>
    public IReadOnlyList<BarTribe> MissingTribes { get => _missingTribes; private set => Set(ref _missingTribes, value); }

    /// <summary>"In this lobby: Beasts, Dragons…" (or that the tavern has only shown them so far).</summary>
    public string BarTribesTip { get => _barTribesTip; private set => Set(ref _barTribesTip, value); }

    /// <summary>"Not in this lobby: Mechs, Pirates…".</summary>
    public string MissingTribesTip { get => _missingTribesTip; private set => Set(ref _missingTribesTip, value); }

    /// <summary>The tier the pool shows ("Tier 4"): the name of its list.</summary>
    public string BrowserTitle { get => _browserTitle; private set => Set(ref _browserTitle, value); }

    /// <summary>What the minion pool shows: the minions of the lobby, or of the one tribe chosen in its head.</summary>
    public string BrowserScope { get => _browserScope; private set => Set(ref _browserScope, value); }

    /// <summary>
    /// Shows only one tribe in the minion pool (the tribe key as parameter); the same tribe again, or an empty key, shows
    /// them all. With the pool closed it opens at the player's tavern tier.
    /// </summary>
    public RelayCommand SelectTribe => _selectTribe ??= new RelayCommand(p =>
    {
        var key = p as string ?? string.Empty;
        _selectedTribe = _selectedTribe == key ? string.Empty : key;
        if (SelectedTier == 0 && _selectedTribe.Length > 0 && _bg is { } bg)
        {
            SelectedTier = Math.Max(1, bg.TechLevel);
            RebuildTiers();
        }

        RebuildTribeChips();
        RebuildBrowser();
        RefreshPool();
    });

    private void RebuildTribeChips()
    {
        var races = _bg?.Races ?? [];
        // A new lobby without the chosen tribe forgets the filter.
        if (_selectedTribe.Length > 0 && races.Count > 0 && !races.Contains(_selectedTribe))
        {
            _selectedTribe = string.Empty;
        }

        // "All tribes" first, lit while no tribe is chosen; no chips while the lobby is read.
        var tip = Loc.T("Overlay.BgPool.TribeTip");
        TribeChips = races.Count == 0 ? [] :
        [
            new TribeChip(string.Empty, Loc.T("Overlay.Browser.AllTribes"), _selectedTribe.Length == 0),
            .. races.Select(r => new TribeChip(r, ToTribeIcon(r).Plural, r == _selectedTribe) { Tip = tip }),
        ];
    }

    /// <summary>The bar's two groups of tribes and their tooltips, rebuilt when the lobby, its confirmation or the card data change.</summary>
    private void UpdateBarTribes(BattlegroundsView? view)
    {
        var races = view?.Races ?? [];
        var confirmed = view?.RacesConfirmed == true && races.Count > 0;
        var season = SeasonTribes(_cards);
        string[] inputs = [.. races, confirmed ? "confirmed" : "guessed", .. season];
        Replace(nameof(BarTribes), inputs, r => r, () =>
        {
            BarTribes = races.Select(r => new BarTribe(r, Missing: false, Guessed: !confirmed)).ToList();
            var names = string.Join(", ", races.Select(r => ToTribeIcon(r).Plural));
            BarTribesTip = races.Count == 0 ? string.Empty : Loc.F(confirmed ? "Overlay.BgBar.PresentTip" : "Overlay.BgBar.GuessedTip", names);

            var missing = confirmed ? season.Where(r => !races.Contains(r)).ToList() : [];
            MissingTribes = missing.Select(r => new BarTribe(r, Missing: true, Guessed: false)).ToList();
            MissingTribesTip = missing.Count == 0 ? string.Empty : Loc.F("Overlay.BgBar.MissingTip", string.Join(", ", missing.Select(r => ToTribeIcon(r).Plural)));
        });
    }

    /// <summary>
    /// The tribes of this season's pool: every tribe with at least <see cref="SeasonTribeMinions"/> pool minions, in key
    /// order (amalgams count for none). Worked out once per card data.
    /// </summary>
    private IReadOnlyList<string> SeasonTribes(CardDb cards)
    {
        if (!ReferenceEquals(cards, _seasonCards))
        {
            _seasonCards = cards;
            _seasonTribes = SeasonTribesOf(cards.BattlegroundsMinions.Select(c => c.Races));
        }

        return _seasonTribes;
    }

    /// <summary>The tribes at least <see cref="SeasonTribeMinions"/> of these minions have (each minion's tribes once), in key order.</summary>
    internal static IReadOnlyList<string> SeasonTribesOf(IEnumerable<IReadOnlyList<string>> minionRaces) =>
    [
        .. minionRaces
            .SelectMany(races => races.Distinct(StringComparer.Ordinal))
            .Where(r => r is not ("ALL" or BgIconSet.Mixed) && BgIconSet.Tribe(r) is not null)
            .GroupBy(r => r, StringComparer.Ordinal)
            .Where(g => g.Count() >= SeasonTribeMinions)
            .Select(g => g.Key)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>Whether a minion with these tribes belongs in the list while a tribe chip is chosen.</summary>
    private bool InChosenTribe(IReadOnlyList<string> races) =>
        _selectedTribe.Length == 0 || races.Contains(_selectedTribe) || races.Contains("ALL");

    private void UpdateBrowserHeading()
    {
        BrowserTitle = SelectedTier == 0 ? string.Empty : Loc.F("Overlay.Browser.Title", SelectedTier);
        BrowserScope = _selectedTribe.Length > 0 ? ToTribeIcon(_selectedTribe).Plural : Loc.T("Overlay.Browser.MinionsInLobby");
    }
}
