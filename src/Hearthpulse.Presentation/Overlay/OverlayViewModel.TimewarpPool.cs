using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The Timewarped cards of this game's pool ("bg-timewarp-pool", at the left edge): one tavern tier at a time (3 or 5;
/// the tier of the Timewarped tavern's last offer), in foldable sections. With the Hearthpulse pool's numbers: the cards
/// for the player's board (its tribe or every tribe) first, then the rest, each by mean place with its tier letter; the
/// letters too wide to rank by and the cards with too few games under "Not enough data". Without them: the cards for the
/// board, then one section per tribe by name, the board's leading tribe first, under one line that says why. Only the
/// first section is open until the player opens another. Shown in a game whose tavern has Timewarped cards; folded to a
/// tab by default where the open list would lie on the leaderboard.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>The panel's default left margin in the overlay files, in units of a 1080-high screen (it is a GameSpot).</summary>
    public const double TimewarpSpotLeft = 12;

    /// <summary>The open panel's width in the panel files, in overlay units.</summary>
    public const double TimewarpWidth = 224;

    private bool _showTimewarpPool;
    private bool _timewarpCollapsed;
    private string _timewarpToggleTip = string.Empty;
    private string _timewarpBoard = string.Empty;
    private string _timewarpBoardTribe = string.Empty;
    private string _timewarpState = string.Empty;
    private string _timewarpSource = string.Empty;
    private string _timewarpHint = string.Empty;
    private SyncList<TierButton> _timewarpTiers = new();
    private IReadOnlyList<TimewarpGroup> _timewarpGroups = [];
    private readonly Dictionary<string, bool> _timewarpOpen = new(StringComparer.Ordinal);
    private IReadOnlyList<BgTimewarpCard>? _timewarpPool;
    private BattlegroundsView? _timewarpView;
    private AppSettings? _timewarpSettings;
    private int _timewarpTier;
    private string _timewarpOffer = string.Empty;
    private RelayCommand? _selectTimewarpTier;
    private RelayCommand? _toggleTimewarp;
    private RelayCommand? _toggleTimewarpGroup;

    /// <summary>The player folded or opened the Timewarped cards: the choice is in the settings, which the host saves.</summary>
    public event Action? TimewarpFoldChanged;

    /// <summary>The panel shows: a Battlegrounds game past the hero pick whose pool has Timewarped cards, and its setting on.</summary>
    public bool ShowTimewarpPool { get => _showTimewarpPool; private set => Set(ref _showTimewarpPool, value); }

    /// <summary>
    /// Only the tab shows (its icon and chevron): the player's last choice (<see cref="AppSettings.TimewarpCollapsed"/>),
    /// else folded where the open list would lie on the leaderboard (<see cref="TimewarpFoldsByDefault"/>).
    /// </summary>
    public bool TimewarpCollapsed
    {
        get => _timewarpCollapsed;
        private set
        {
            if (Set(ref _timewarpCollapsed, value))
            {
                Raise(nameof(TimewarpToggleGlyph));
                TimewarpToggleTip = ToggleTip();
            }
        }
    }

    /// <summary>The chevron: right (open from the edge) on the tab, left (fold to the edge) on the open list.</summary>
    public string TimewarpToggleGlyph => TimewarpCollapsed ? "\U000F0142" : "\U000F0141";

    /// <summary>The chevron's tip and name in the current language (set again by the first update after a language change).</summary>
    public string TimewarpToggleTip { get => _timewarpToggleTip; private set => Set(ref _timewarpToggleTip, value); }

    /// <summary>"Your board: Elementals", "Your board: mixed" or "Empty board — tiers for all boards".</summary>
    public string TimewarpBoard { get => _timewarpBoard; private set => Set(ref _timewarpBoard, value); }

    /// <summary>The board's tribe key for its glyph (MIXED for a mixed board); empty for an empty board.</summary>
    public string TimewarpBoardTribe { get => _timewarpBoardTribe; private set => Set(ref _timewarpBoardTribe, value); }

    /// <summary>Why the letters are missing (loading, no pool set up, offline, nothing published yet…); empty while the pool's numbers are in.</summary>
    public string TimewarpState { get => _timewarpState; private set => Set(ref _timewarpState, value); }

    /// <summary>Where the numbers come from ("Hearthpulse stats pool"); empty without numbers.</summary>
    public string TimewarpSource { get => _timewarpSource; private set => Set(ref _timewarpSource, value); }

    /// <summary>The tiers that have Timewarped cards (3 and 5), the one on show selected.</summary>
    public IReadOnlyList<TierButton> TimewarpTiers => _timewarpTiers;

    /// <summary>How the list is ordered while the pool's numbers are not in ("by tribe, your board's first"); empty with them.</summary>
    public string TimewarpHint { get => _timewarpHint; private set => Set(ref _timewarpHint, value); }

    /// <summary>The sections of the tier on show (see the class summary).</summary>
    public IReadOnlyList<TimewarpGroup> TimewarpGroups { get => _timewarpGroups; private set => Set(ref _timewarpGroups, value); }

    /// <summary>Shows the Timewarped cards of a tier (its number as parameter).</summary>
    public RelayCommand SelectTimewarpTier => _selectTimewarpTier ??= new RelayCommand(p =>
    {
        _timewarpTier = Convert.ToInt32(p, CultureInfo.InvariantCulture);
        _timewarpPool = null;
        RebuildTimewarp();
    });

    /// <summary>Opens or folds a section (its key as parameter); the choice holds for the rest of the game.</summary>
    public RelayCommand ToggleTimewarpGroup => _toggleTimewarpGroup ??= new RelayCommand(p =>
    {
        if (p is string key && TimewarpGroups.FirstOrDefault(g => g.Key == key) is { } group)
        {
            _timewarpOpen[key] = !group.Expanded;
            _timewarpPool = null;
            RebuildTimewarp();
        }
    });

    /// <summary>Folds the panel to its tab, or opens it again; the choice is kept in the settings.</summary>
    public RelayCommand ToggleTimewarp => _toggleTimewarp ??= new RelayCommand(_ =>
    {
        var folded = !TimewarpCollapsed;
        TimewarpCollapsed = folded;
        if (_timewarpSettings is { } settings)
        {
            settings.TimewarpCollapsed = folded;
            TimewarpFoldChanged?.Invoke();
        }
    });

    /// <summary>
    /// The open list at its default spot would lie on the leaderboard: the game draws it at the left edge of its centred
    /// 4:3 area, left of the panel's right edge on screens narrower than 16:9 and at a large overlay scale. The surface is
    /// in overlay units (<paramref name="surfaceHeight"/> = 1080 / overlay scale); unknown (0), the panel stays open.
    /// </summary>
    public static bool TimewarpFoldsByDefault(double surfaceWidth, double surfaceHeight) =>
        surfaceWidth > 0 && surfaceHeight > 0
        && LeaderboardGeometry.Left(surfaceWidth, surfaceHeight) < (TimewarpSpotLeft * surfaceHeight / 1080) + TimewarpWidth;

    /// <summary>
    /// The line in place of the letters while the pool's numbers are not in, by the state of the pool's answer
    /// (<c>Overlay.Timewarp.State.*</c>, for the tavern's own letters too). No default branch: a new state is a build
    /// error (CS8509) until it has its words.
    /// </summary>
#pragma warning disable CS8524 // Justification: states come only from Core's named values; a discard arm would also hide CS8509 for a new one.
    public static string TimewarpStateText(OwnStatsState state) => state switch
    {
        OwnStatsState.Ok => string.Empty,
        OwnStatsState.Loading => Loc.T("Overlay.Timewarp.State.Loading"),
        OwnStatsState.NotConfigured => Loc.T("Overlay.Timewarp.State.NotConfigured"),
        OwnStatsState.Offline => Loc.T("Overlay.Timewarp.State.Offline"),
        OwnStatsState.NotPublished => Loc.T("Overlay.Timewarp.State.NotPublished"),
        OwnStatsState.Rebuilding => Loc.T("Overlay.Timewarp.State.Rebuilding"),
        OwnStatsState.NoWindow => Loc.T("Overlay.Timewarp.State.NoWindow"),
        OwnStatsState.Unsupported => Loc.T("Overlay.Timewarp.State.Unsupported"),
    };
#pragma warning restore CS8524

    private void UpdateTimewarpPool(BattlegroundsView? view, AppSettings settings)
    {
        _timewarpSettings = settings;
        var timewarp = view is { IsHeroSelection: false } ? view.Timewarp : null;
        ShowTimewarpPool = settings.ShowTimewarpPool && timewarp is { Pool.Count: > 0 };
        if (view is null)
        {
            // A new game starts at the default tier, with only the first section open.
            _timewarpTier = 0;
            _timewarpOffer = string.Empty;
            _timewarpOpen.Clear();
        }

        TimewarpCollapsed = settings.TimewarpCollapsed ?? TimewarpFoldsByDefault(_surfaceWidth, _surfaceHeight);
        _timewarpView = ShowTimewarpPool ? view : null;
        RebuildTimewarp();
    }

    private string ToggleTip() => Loc.T(TimewarpCollapsed ? "Overlay.Timewarp.Expand" : "Overlay.Timewarp.Collapse");

    /// <summary>The panel's lines and rows, rebuilt when the pool, its state, the board's tribe, the offer or the tier changed.</summary>
    private void RebuildTimewarp()
    {
        if (_timewarpView?.Timewarp is not { } timewarp)
        {
            _timewarpPool = null;
            return;
        }

        var offer = string.Join(',', timewarp.Offer.Select(c => c.CardId));
        var key = string.Join('|', timewarp.State, timewarp.Table?.Key ?? "-", timewarp.Table?.Tribe ?? "-", offer, _timewarpTier);
        // The tracker keeps one Pool list until the slice or the board's tribe changes; a language change clears the key.
        if (ReferenceEquals(timewarp.Pool, _timewarpPool) && _fingerprints.GetValueOrDefault("Timewarp") == key)
        {
            return;
        }

        var tiers = timewarp.Pool.Select(c => c.Tier).Where(t => t > 0).Distinct().Order().ToList();
        if (offer.Length > 0 && offer != _timewarpOffer
            && timewarp.Offer.Select(c => c.Tier).Where(tiers.Contains).GroupBy(t => t).OrderByDescending(g => g.Count()).FirstOrDefault() is { } offered)
        {
            // A new offer of the Timewarped tavern: show its tier.
            _timewarpTier = offered.Key;
        }

        _timewarpOffer = offer;
        if (!tiers.Contains(_timewarpTier))
        {
            _timewarpTier = tiers.Contains(3) ? 3 : tiers.FirstOrDefault();
        }

        _timewarpPool = timewarp.Pool;
        _fingerprints["Timewarp"] = string.Join('|', timewarp.State, timewarp.Table?.Key ?? "-", timewarp.Table?.Tribe ?? "-", offer, _timewarpTier);
        TimewarpToggleTip = ToggleTip();
        // Named apart from the minion pool's tabs: both panels can be open at once.
        Sync(ref _timewarpTiers, nameof(TimewarpTiers), tiers
            .Select(t => new TierButton(t, IsCurrent: false, IsSelected: t == _timewarpTier, Locked: false) { Name = Loc.F("Overlay.Timewarp.TierTab", t) })
            .ToList());

        var table = timewarp.Table;
        TimewarpBoardTribe = table?.Key ?? string.Empty;
        TimewarpBoard = table is null ? Loc.T("Overlay.Timewarp.EmptyBoard")
            : table.Key == BgIconSet.Mixed ? Loc.T("Overlay.Timewarp.MixedBoard")
            : Loc.F("Overlay.Timewarp.BoardTribe", ToTribeIcon(table.Key).Plural);

        var graded = timewarp.State == OwnStatsState.Ok;
        TimewarpState = TimewarpStateText(timewarp.State);
        TimewarpSource = graded ? Loc.T("Overlay.Source.Pool") : string.Empty;
        TimewarpHint = graded ? string.Empty : Loc.T("Overlay.Timewarp.ByTribeHint");

        var inShop = timewarp.Offer.Select(c => c.CardId).ToHashSet(StringComparer.Ordinal);
        var cards = timewarp.Pool.Where(c => c.Tier == _timewarpTier).ToList();
        var byName = StringComparer.Create(CultureInfo.CurrentCulture, ignoreCase: true);
        // A board of one tribe takes that tribe's cards and the cards of every tribe; a mixed board still leads the
        // tribes' sections with its most common tribe.
        var fitTribe = table is { Key: not BgIconSet.Mixed } ? table.Key : string.Empty;
        var leadTribe = table is { Count: > 0 } ? table.Tribe : string.Empty;
        var groups = new List<TimewarpGroup>();
        if (graded)
        {
            // By place, so the medals' colours split each section; a letter too wide to rank by goes under "Not enough
            // data", dimmed and by place, before the cards without one.
            var lettered = cards.Where(c => c.Letter is { Length: > 0 }).OrderBy(c => c.Placement ?? double.MaxValue).ThenBy(c => c.Name, byName).ToList();
            var ranked = lettered.Where(c => c.Rankable).ToList();
            Add("fit", Loc.T("Overlay.Timewarp.Group.Fit"), fitTribe, ranked.Where(Fits), showTribe: true);
            Add("rest", Loc.T(groups.Count > 0 ? "Overlay.Timewarp.Group.Rest" : "Overlay.Timewarp.Group.All"), string.Empty, ranked.Where(c => !Fits(c)), showTribe: true);
            Add("few", Loc.T("Overlay.Timewarp.FewDataGroup"), string.Empty,
                lettered.Where(c => !c.Rankable).Concat(cards.Where(c => c.Letter is not { Length: > 0 }).OrderBy(c => c.Name, byName)), showTribe: true);
        }
        else
        {
            Add("fit", Loc.T("Overlay.Timewarp.Group.Fit"), fitTribe, cards.Where(Fits).OrderBy(c => c.Name, byName), showTribe: false);
            var byTribe = cards.Where(c => !Fits(c)).GroupBy(FirstTribe, StringComparer.Ordinal)
                .Select(g => (Tribe: g.Key, Title: TribeTitle(g.Key), Cards: g.OrderBy(c => c.Name, byName)))
                .OrderBy(g => g.Tribe == leadTribe ? 0 : g.Tribe is "ALL" ? 2 : g.Tribe.Length == 0 ? 3 : 1)
                .ThenBy(g => g.Title, byName);
            foreach (var (tribe, title, tribeCards) in byTribe)
            {
                Add("tribe:" + tribe, title, tribe, tribeCards, showTribe: false);
            }
        }

        TimewarpGroups = groups;

        void Add(string key, string title, string tribe, IEnumerable<BgTimewarpCard> members, bool showTribe)
        {
            var rows = members.Select(c => Row(c, graded, showTribe)).ToList();
            if (rows.Count > 0)
            {
                var open = _timewarpOpen.TryGetValue(key, out var chosen) ? chosen : groups.Count == 0;
                groups.Add(new TimewarpGroup(key, title, tribe, open, Loc.P("Overlay.Timewarp.GroupName", rows.Count, title), rows));
            }
        }

        IReadOnlyList<string> RacesOf(BgTimewarpCard card) => _cards.Get(card.CardId)?.Races ?? [];

        bool Fits(BgTimewarpCard card) => fitTribe.Length > 0 && RacesOf(card) is var races && (races.Contains(fitTribe) || races.Contains("ALL"));

        string FirstTribe(BgTimewarpCard card) => RacesOf(card) is var races && races.Contains("ALL") ? "ALL" : races.FirstOrDefault(r => r is not "INVALID") ?? string.Empty;

        string TribeTitle(string tribe) => tribe.Length == 0 ? Loc.T("Overlay.Browser.Neutral") : tribe == "ALL" ? Loc.T("Overlay.Browser.AllTribes") : ToTribeIcon(tribe).Plural;

        TimewarpRow Row(BgTimewarpCard card, bool graded, bool showTribe)
        {
            var lettered = graded && card.Letter is { Length: > 0 };
            var place = lettered && card.Placement is { } p ? p.ToString("0.00", CultureInfo.CurrentCulture) : string.Empty;
            var few = Loc.T("Overlay.Timewarp.FewDataGroup");
            // An empty board takes every board's numbers, which the board line already says.
            var allBoards = lettered && card.AllTribes && table is not null;
            var games = card.Games > 0 ? Loc.P("Overlay.Source.Games", card.Games) : string.Empty;
            // "N games, ±h places": h is half the place's interval (in Duos in team places, as the pool gives it).
            var spread = lettered && games.Length > 0 && card.HalfWidth is { } h
                ? Loc.F("Overlay.Timewarp.Spread", games, h.ToString("0.00", CultureInfo.CurrentCulture))
                : games;
            var lines = new List<string>();
            if (inShop.Contains(card.CardId))
            {
                lines.Add(Loc.T("Overlay.Timewarp.InShop"));
            }

            if (lettered)
            {
                lines.Add(string.Join(" · ", new[] { card.Letter!, Loc.F("Overlay.Timewarp.Place", place), spread }.Where(s => s.Length > 0)));
                if (allBoards)
                {
                    lines.Add(Loc.T("Overlay.Timewarp.AllBoardsTip"));
                }

                if (!card.Rankable)
                {
                    lines.Add(Loc.T("Overlay.Timewarp.RoughTip"));
                }
            }
            else if (graded)
            {
                lines.Add(games.Length > 0 ? Loc.F("Overlay.Timewarp.FewCaption", games) : few);
            }

            return new TimewarpRow(
                card.CardId,
                card.Name,
                lettered ? card.Letter! : string.Empty,
                lettered ? place : few,
                lettered ? place : graded ? "–" : string.Empty,
                graded,
                lettered && !card.Rankable,
                allBoards ? Loc.T("Overlay.Timewarp.AllBoards") : string.Empty,
                showTribe ? FirstTribe(card) : string.Empty,
                inShop.Contains(card.CardId),
                string.Join('\n', lines));
        }
    }
}
