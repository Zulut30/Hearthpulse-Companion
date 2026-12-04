using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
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
/// The Battlegrounds hub at the top right ("bg-hub", task P2a): the turn, then three tabs - "Tiers" (the lobby's minions of
/// a tavern tier, the former minion pool), "Strategies" (P2b's panel) and "Lobby" (leaderboard ratings under the
/// opponents' MMR setting, the lobby's tribes and the missing ones, the session's MMR and the latest games). The tab and
/// whether it is folded are kept in the settings. Everything is rebuilt only when its inputs change.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>The hub's tabs, as <see cref="AppSettings.BgHubTab"/> stores them.</summary>
    public const string HubTiers = "Tiers";
    public const string HubStrategies = "Strategies";
    public const string HubLobby = "Lobby";

    /// <summary>How many of the latest games the "Lobby" tab lists.</summary>
    internal const int HubGameCount = 5;

    private bool _showBgHub;
    private bool _hubCollapsed;
    private string _hubTab = HubTiers;
    private string _hubToggleTip = string.Empty;
    private string _hubTierHint = string.Empty;
    private bool _hubOpenedByPool;
    private AppSettings? _hubSettings;
    private SyncList<HubRating> _hubRatings = new();
    private bool _showHubRatings;
    private IReadOnlyList<HubTribe> _hubTribes = [];
    private IReadOnlyList<HubTribe> _hubMissingTribes = [];
    private bool _hubTribesGuessed;
    private string _hubMmrStart = string.Empty;
    private string _hubMmrNow = string.Empty;
    private string _hubMmrDelta = string.Empty;
    private int _hubMmrDeltaValue;
    private bool _hubHasStart;
    private IReadOnlyList<GameRecord> _recentGames = [];
    private IReadOnlyList<HubGame> _hubGames = [];
    private RelayCommand? _selectHubTab;
    private RelayCommand? _toggleHub;
    private RelayCommand? _showHubTier;

    /// <summary>The player changed the hub's tab or folded it: the choice is in the settings, which the host saves.</summary>
    public event Action? BgHubChanged;

    /// <summary>The hub shows: a Battlegrounds game past the hero pick, with its setting on or opened by the bar's "Pool" button.</summary>
    public bool ShowBgHub { get => _showBgHub; private set => Set(ref _showBgHub, value); }

    /// <summary>The hub's default spot in the overlay files: its top and right margins, in overlay units.</summary>
    public const double HubSpotTop = 172;
    public const double HubSpotRight = 12;

    /// <summary>The open hub's width in the panel files, in overlay units.</summary>
    public const double HubWidth = 340;

    /// <summary>
    /// The open hub at its default spot would lie on the tavern's cards: the game draws its seven around the screen's
    /// centre at its own size, so the hub, anchored right and scaled with the overlay, reaches over the last card on
    /// screens narrower than 16:9 and at a large overlay scale (overlay scales above 1.34 on 16:9, 1.07 on 16:10, 0.66 on
    /// 4:3). It runs from under the top to the screen's bottom, so it always spans the row's height. The surface is in
    /// overlay units (<paramref name="surfaceHeight"/> = 1080 / overlay scale); unknown (0), the hub stays open.
    /// </summary>
    public static bool HubFoldsByDefault(double surfaceWidth, double surfaceHeight)
    {
        if (surfaceWidth <= 0 || surfaceHeight <= 0)
        {
            return false;
        }

        var toSurface = surfaceHeight / 1080;
        var tavernRight = (surfaceWidth / 2) + ((((ShopRowWidth - ShopMinionPitch) / 2) + (TripleGlowWidth / 2)) * toSurface);
        return surfaceWidth - HubSpotRight - HubWidth < tavernRight;
    }

    /// <summary>
    /// Only the head and the tabs show: the player's last choice (<see cref="AppSettings.BgHubCollapsed"/>), else folded
    /// where the open hub would lie on the tavern's cards (<see cref="HubFoldsByDefault"/>).
    /// </summary>
    public bool HubCollapsed
    {
        get => _hubCollapsed;
        private set
        {
            if (Set(ref _hubCollapsed, value))
            {
                Raise(nameof(HubToggleGlyph));
                HubToggleTip = Loc.T(value ? "Overlay.BgHub.Expand" : "Overlay.BgHub.Collapse");
            }
        }
    }

    /// <summary>The chevron: down to open the folded hub, up to fold it.</summary>
    public string HubToggleGlyph => HubCollapsed ? "\U000F0140" : "\U000F0143";

    /// <summary>The chevron's tip and name in the current language.</summary>
    public string HubToggleTip { get => _hubToggleTip; private set => Set(ref _hubToggleTip, value); }

    /// <summary>The tab on show: <see cref="HubTiers"/>, <see cref="HubStrategies"/> or <see cref="HubLobby"/>.</summary>
    public string HubTab
    {
        get => _hubTab;
        private set
        {
            if (Set(ref _hubTab, value))
            {
                Raise(nameof(HubOnTiers));
                Raise(nameof(HubOnStrategies));
                Raise(nameof(HubOnLobby));
            }
        }
    }

    /// <summary>The "Tiers" tab's state; set true by its tab button (a false from the button group is ignored).</summary>
    public bool HubOnTiers { get => HubTab == HubTiers; set => OnHubTab(HubTiers, value); }

    /// <summary>The "Strategies" tab's state: the tab of P2b's <c>BgStrategiesPanel</c> (the <c>StrategiesHost</c> slot).</summary>
    public bool HubOnStrategies { get => HubTab == HubStrategies; set => OnHubTab(HubStrategies, value); }

    /// <summary>The "Lobby" tab's state.</summary>
    public bool HubOnLobby { get => HubTab == HubLobby; set => OnHubTab(HubLobby, value); }

    /// <summary>"Choose a tavern tier…" while no tier is on show in the "Tiers" tab (folded); empty otherwise.</summary>
    public string HubTierHint { get => _hubTierHint; private set => Set(ref _hubTierHint, value); }

    /// <summary>Shows a tab (its name as parameter) and opens the folded hub.</summary>
    public RelayCommand SelectHubTab => _selectHubTab ??= new RelayCommand(p => OpenHub(p as string ?? HubTiers));

    /// <summary>Folds the hub to its head and tabs, or opens it again; the choice is kept in the settings.</summary>
    public RelayCommand ToggleHub => _toggleHub ??= new RelayCommand(_ =>
    {
        HubCollapsed = !HubCollapsed;
        SaveHub();
        ShowOwnTierIfNone();
        RefreshPool();
    });

    /// <summary>
    /// A tier shield of the "Tiers" tab: shows that tier (its number as parameter). Unlike <see cref="SelectTier"/> the
    /// tier on show stays on a second press, so exactly one shield is chosen.
    /// </summary>
    public RelayCommand ShowHubTier => _showHubTier ??= new RelayCommand(p =>
    {
        if (Convert.ToInt32(p, CultureInfo.InvariantCulture) != SelectedTier)
        {
            SelectTier.Execute(p);
        }
    });

    /// <summary>The lobby's players with the public leaderboard's rating; shown only while the opponents' MMR setting is on.</summary>
    public IReadOnlyList<HubRating> HubRatings => _hubRatings;

    /// <summary>The ratings block shows: the opponents' MMR setting is on and the lobby has opponents.</summary>
    public bool ShowHubRatings { get => _showHubRatings; private set => Set(ref _showHubRatings, value); }

    /// <summary>This lobby's tribes, in the game's order.</summary>
    public IReadOnlyList<HubTribe> HubTribes { get => _hubTribes; private set => Set(ref _hubTribes, value); }

    /// <summary>The season's tribes this lobby lacks; empty until the game tells the lobby.</summary>
    public IReadOnlyList<HubTribe> HubMissingTribes { get => _hubMissingTribes; private set => Set(ref _hubMissingTribes, value); }

    /// <summary>The lobby's tribes are only those seen in the tavern so far.</summary>
    public bool HubTribesGuessed { get => _hubTribesGuessed; private set => Set(ref _hubTribesGuessed, value); }

    /// <summary>The session's first rating ("6,751"); "—" without one.</summary>
    public string HubMmrStart { get => _hubMmrStart; private set => Set(ref _hubMmrStart, value); }

    /// <summary>The rating now ("6,779"); "—" while none is known.</summary>
    public string HubMmrNow { get => _hubMmrNow; private set => Set(ref _hubMmrNow, value); }

    /// <summary>"+28" / "−12" since the session's start; empty without a change.</summary>
    public string HubMmrDelta { get => _hubMmrDelta; private set => Set(ref _hubMmrDelta, value); }

    /// <summary>The number behind <see cref="HubMmrDelta"/>, for its colour.</summary>
    public int HubMmrDeltaValue { get => _hubMmrDeltaValue; private set => Set(ref _hubMmrDeltaValue, value); }

    /// <summary>The session has a start of its own (Solo): the "Start" cell shows. Duos has none.</summary>
    public bool HubHasStart { get => _hubHasStart; private set => Set(ref _hubHasStart, value); }

    /// <summary>The latest <see cref="HubGameCount"/> games of the mode in play (Solo or Duos), newest first.</summary>
    public IReadOnlyList<HubGame> HubGames { get => _hubGames; private set => Set(ref _hubGames, value); }

    /// <summary>
    /// The player's latest Battlegrounds games from the history, newest first: the hosts read them off the UI thread at
    /// start and after the history changes. Only <see cref="GameRecord.Mode"/>, hero, place and ratings are used.
    /// </summary>
    public void SetRecentBattlegrounds(IReadOnlyList<GameRecord> games)
    {
        _recentGames = games;
        _fingerprints.Remove(nameof(HubGames));
        RebuildHubGames(_bg?.IsDuos ?? false);
    }

    /// <summary>Every snapshot: whether the hub shows, its tab from the settings, and the "Lobby" tab's blocks.</summary>
    private void UpdateBgHub(BattlegroundsView? view, LiveSnapshot snapshot, AppSettings settings)
    {
        if (!ReferenceEquals(settings, _hubSettings))
        {
            _hubSettings = settings;
            HubTab = settings.BgHubTab is HubStrategies or HubLobby ? settings.BgHubTab : HubTiers;
        }

        FoldHubByDefault();
        if (view is null or { IsHeroSelection: true })
        {
            _hubOpenedByPool = false;
        }

        ShowBgHub = view is { IsHeroSelection: false } && (settings.ShowBgHub || _hubOpenedByPool);
        HubToggleTip = Loc.T(HubCollapsed ? "Overlay.BgHub.Expand" : "Overlay.BgHub.Collapse");
        if (view is null)
        {
            return;
        }

        ShowOwnTierIfNone();

        UpdateHubRatings(view, snapshot, settings);
        UpdateHubTribes(view);
        UpdateHubMmr(view, snapshot);
        RebuildHubGames(view.IsDuos);
    }

    private void OnHubTab(string tab, bool on)
    {
        if (on && HubTab != tab)
        {
            OpenHub(tab);
        }
    }

    /// <summary>Shows <paramref name="tab"/>, opened, and keeps the choice.</summary>
    private void OpenHub(string tab)
    {
        HubTab = tab;
        HubCollapsed = false;
        SaveHub();
        ShowOwnTierIfNone();
        RefreshPool();
    }

    /// <summary>
    /// The open "Tiers" tab always has a tier on show: with none chosen it opens on the player's tavern tier. No setting
    /// changes, so the hub still folds by default where it would lie on the tavern.
    /// </summary>
    private void ShowOwnTierIfNone()
    {
        if (SelectedTier == 0 && ShowBgHub && !HubCollapsed && HubTab == HubTiers && _bg is { IsHeroSelection: false } bg)
        {
            SelectedTier = Math.Max(1, bg.TechLevel);
            RebuildTiers();
            RebuildBrowser();
        }
    }

    /// <summary>Without the player's choice the hub folds where it would lie on the tavern's cards; on each update and resize.</summary>
    private void FoldHubByDefault()
    {
        if (_hubSettings is { } settings && (settings.BgHubCollapsed ?? HubFoldsByDefault(_surfaceWidth, _surfaceHeight)) is var folded && folded != HubCollapsed)
        {
            HubCollapsed = folded;
            RefreshPool();
        }
    }

    private void SaveHub()
    {
        if (_hubSettings is { } settings && (settings.BgHubTab != HubTab || settings.BgHubCollapsed != HubCollapsed))
        {
            settings.BgHubTab = HubTab;
            settings.BgHubCollapsed = HubCollapsed;
            BgHubChanged?.Invoke();
        }
    }

    /// <summary>
    /// The ratings of Blizzard's public leaderboard for the lobby's players (docs/bg-opponent-mmr.md), only while its
    /// setting is on: with it off the session gives no names or ratings and the block hides. The player's own line
    /// carries their own rating.
    /// </summary>
    private void UpdateHubRatings(BattlegroundsView view, LiveSnapshot snapshot, AppSettings settings)
    {
        var rows = new List<HubRating>();
        if (settings.ShowBgOpponentMmr && view.Opponents.Count > 0)
        {
            foreach (var o in view.Opponents)
            {
                var named = o.PlayerName is { Length: > 0 };
                var (value, tip) = MmrText(o.Mmr);
                rows.Add(new HubRating(o.Place, named ? o.PlayerName! : o.HeroName, named, value, tip, o.Dead, You: false));
            }

            var own = snapshot.Rating is null ? 0 : view.IsDuos ? snapshot.Rating.Duos : snapshot.Rating.Solo;
            rows.Add(new HubRating(view.Place, Loc.T("Overlay.BgHub.You"), true, own > 0 ? own.ToString("N0", CultureInfo.CurrentCulture) : Unrated,
                string.Empty, view.Health <= 0, You: true));
        }

        var ordered = rows.OrderBy(r => Places.SortKey(r.Place)).Select((r, i) => r with { Shaded = i % 2 == 1 }).ToList();
        Replace(nameof(HubRatings), ordered, r => $"{r.Place}{r.Name}{r.Value}{r.Tip}{r.Dead}", () => Sync(ref _hubRatings, nameof(HubRatings), ordered));
        ShowHubRatings = ordered.Count > 0;
    }

    /// <summary>A rating that is no number (yet): still loading, or no single leaderboard row to take it from.</summary>
    private const string Unrated = "…";

    /// <summary>
    /// An opponent's rating in words for its status (docs/bg-opponent-mmr.md, "Contract"), and why when it is no number.
    /// Two marks only (task 2026-12-04): "&lt;8,000" off the public table and "…" for a rating not known, the tip saying
    /// whether it is loading or the name is on several rows; with no name or table at all the cell stays empty.
    /// </summary>
    internal static (string Value, string Tip) MmrText(BgOpponentMmr? mmr) => mmr switch
    {
        { Status: BgMmrStatus.Found, Rating: { } rating } => (rating.ToString("N0", CultureInfo.CurrentCulture), string.Empty),
        { Status: BgMmrStatus.BelowThreshold } => ("<" + (mmr.Floor ?? 8000).ToString("N0", CultureInfo.CurrentCulture), Loc.T("Overlay.BgHub.Mmr.BelowTip")),
        { Status: BgMmrStatus.Ambiguous } => (Unrated, Loc.T("Overlay.BgHub.Mmr.AmbiguousTip")),
        { Status: BgMmrStatus.Loading } => (Unrated, Loc.T("Overlay.BgHub.Mmr.LoadingTip")),
        _ => (string.Empty, string.Empty),
    };

    /// <summary>The lobby's tribes and, once the game told them, the season's tribes it lacks.</summary>
    private void UpdateHubTribes(BattlegroundsView view)
    {
        var races = view.Races;
        var confirmed = view.RacesConfirmed && races.Count > 0;
        var season = SeasonTribes(_cards);
        string[] inputs = [.. races, confirmed ? "confirmed" : "guessed", .. season, _locale];
        Replace(nameof(HubTribes), inputs, r => r, () =>
        {
            HubTribes = races.Select(r => new HubTribe(r, ToTribeIcon(r).Plural, Missing: false, Guessed: !confirmed)).ToList();
            HubMissingTribes = confirmed
                ? season.Where(r => !races.Contains(r)).Select(r => new HubTribe(r, ToTribeIcon(r).Plural, Missing: true, Guessed: false)).ToList()
                : [];
            HubTribesGuessed = !confirmed && races.Count > 0;
        });
    }

    /// <summary>
    /// The session's MMR as the session panel reads it: now is the client's rating of the mode in play, the start the
    /// session's first Solo rating; Duos has no start of its own.
    /// </summary>
    private void UpdateHubMmr(BattlegroundsView view, LiveSnapshot snapshot)
    {
        var session = snapshot.Session;
        var now = snapshot.Rating is null ? 0 : view.IsDuos ? snapshot.Rating.Duos : snapshot.Rating.Solo;
        if (now <= 0 && !view.IsDuos)
        {
            now = session.CurrentRating ?? 0;
        }

        var start = view.IsDuos ? null : session.StartRating;
        HubHasStart = !view.IsDuos;
        HubMmrStart = start is { } s ? s.ToString("N0", CultureInfo.CurrentCulture) : "—";
        HubMmrNow = now > 0 ? now.ToString("N0", CultureInfo.CurrentCulture) : "—";
        var delta = start is { } from && now > 0 ? now - from : 0;
        HubMmrDeltaValue = delta;
        HubMmrDelta = Signed(delta);
    }

    /// <summary>The latest games of the mode in play, rebuilt when the games, the mode or the card data change.</summary>
    private void RebuildHubGames(bool duos)
    {
        var mode = duos ? "Duos" : "Battlegrounds";
        var games = _recentGames.Where(g => g.Mode == mode && g.Placement > 0).Take(HubGameCount).ToList();
        // A language switch clears the fingerprints (OnLanguageChanged), so the places are worded again.
        string[] inputs = [mode, _locale, .. games.Select(g => $"{g.Key}{g.Placement}{g.RatingDelta}{g.HeroCardId}")];
        Replace(nameof(HubGames), inputs, k => k, () =>
        {
            var cut = duos ? 2 : 4;
            HubGames = games.Select((g, i) => new HubGame(g.HeroCardId, g.HeroCardId.Length > 0 ? _cards.NameOf(g.HeroCardId) : "—", g.Placement, Ordinal(g.Placement),
                g.Placement <= cut, g.RatingDelta is { } d ? Signed(d) is { Length: > 0 } text ? text : "0" : "—", g.RatingDelta ?? 0) { Shaded = i % 2 == 1 }).ToList();
        });
    }

    private static string Signed(int value) => value > 0 ? $"+{value}" : value < 0 ? $"−{-value}" : string.Empty;
}
