using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The lobby's tribes as chips in the Library's head that filter it (one tribe at a time; the same chip again, or "All
/// tribes", shows every tribe), and the season's tribes the lobby panel checks the lobby against.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>Fewest pool minions of a tribe for it to be in this season's rotation: a tribe the pool keeps two of is not.</summary>
    internal const int SeasonTribeMinions = 5;

    private string _selectedTribe = string.Empty;
    private IReadOnlyList<TribeChip> _tribeChips = Array.Empty<TribeChip>();
    private CardDb? _seasonCards;
    private IReadOnlyList<string> _seasonTribes = [];
    private RelayCommand? _selectTribe;

    public IReadOnlyList<TribeChip> TribeChips { get => _tribeChips; private set => Set(ref _tribeChips, value); }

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
        TribeChips = races.Count == 0 ? [] :
        [
            new TribeChip(string.Empty, Loc.T("Overlay.Browser.AllTribes"), _selectedTribe.Length == 0),
            .. races.Select(r => new TribeChip(r, ToTribeIcon(r).Plural, r == _selectedTribe)),
        ];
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
}
