using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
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
/// The Battlegrounds lobby panel left of the game's leaderboard ("bg-lobby", task 2026-12-04 after HSReplay): leaderboard
/// ratings under the opponents' MMR setting, the lobby's tribes and the season's missing ones, the session's MMR and the
/// latest games, each under a title band. It folds to its title, by default where the screen has no room left of the
/// leaderboard; the player's choice is kept in <see cref="AppSettings.BgLobbyCollapsed"/>. Everything is rebuilt only
/// when its inputs change.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>How many of the latest games the panel lists.</summary>
    internal const int LobbyGameCount = 5;

    /// <summary>The panel's default left and top margins in the overlay files, in units of a 1080-high screen (it is a GameSpot).</summary>
    public const double LobbySpotLeft = 8;
    public const double LobbySpotTop = 24;

    /// <summary>The panel's width in the panel files, in overlay units.</summary>
    public const double LobbyWidth = 220;

    /// <summary>
    /// The open panel's height with every block full (eight ratings, two rows of tribes, MMR, five games) and the room
    /// the counters' row keeps under the leaderboard, in overlay units: the open panel should end above it.
    /// </summary>
    public const double LobbyOpenHeight = 620;
    public const double LobbyBottomRoom = 100;

    private bool _showBgLobby;
    private bool _lobbyCollapsed;
    private string _lobbyToggleTip = string.Empty;
    private string _lobbyWaitText = string.Empty;
    private AppSettings? _lobbySettings;
    private SyncList<LobbyRating> _lobbyRatings = new();
    private bool _showLobbyRatings;
    private bool _showLobbyRatingsOff;
    private RelayCommand? _turnOnLobbyRatings;
    private bool _lobbyGamesHaveMmr;
    private IReadOnlyList<LobbyTribe> _lobbyTribes = [];
    private IReadOnlyList<LobbyTribe> _lobbyMissingTribes = [];
    private bool _lobbyTribesGuessed;
    private string _lobbyMmrStart = string.Empty;
    private string _lobbyMmrNow = string.Empty;
    private string _lobbyMmrDelta = string.Empty;
    private int _lobbyMmrDeltaValue;
    private bool _lobbyHasStart;
    private IReadOnlyList<GameRecord> _recentGames = [];
    private IReadOnlyList<LobbyGame> _lobbyGames = [];
    private RelayCommand? _toggleLobby;

    /// <summary>The panel shows: a Battlegrounds game past the hero pick, with its setting on.</summary>
    public bool ShowBgLobby { get => _showBgLobby; private set => Set(ref _showBgLobby, value); }

    /// <summary>
    /// Only the title shows: the player's last choice (<see cref="AppSettings.BgLobbyCollapsed"/>), else folded where the
    /// open panel would lie on the leaderboard (<see cref="LobbyFoldsByDefault"/>).
    /// </summary>
    public bool LobbyCollapsed
    {
        get => _lobbyCollapsed;
        private set
        {
            if (Set(ref _lobbyCollapsed, value))
            {
                Raise(nameof(LobbyToggleGlyph));
                LobbyToggleTip = Loc.T(value ? "Overlay.BgLobby.Expand" : "Overlay.BgLobby.Collapse");
            }
        }
    }

    /// <summary>The chevron: down to open the folded panel, up to fold it.</summary>
    public string LobbyToggleGlyph => LobbyCollapsed ? "\U000F0140" : "\U000F0143";

    /// <summary>The chevron's tip and name in the current language.</summary>
    public string LobbyToggleTip { get => _lobbyToggleTip; private set => Set(ref _lobbyToggleTip, value); }

    /// <summary>Folds the panel to its title, or opens it again; the choice is kept in the settings.</summary>
    public RelayCommand ToggleLobby => _toggleLobby ??= new RelayCommand(_ =>
    {
        LobbyCollapsed = !LobbyCollapsed;
        if (_lobbySettings is { } settings)
        {
            settings.BgLobbyCollapsed = LobbyCollapsed;
            BgHubChanged?.Invoke();
        }
    });

    /// <summary>
    /// The line in place of the lobby's tribes (the lobby panel and the Library's filter) while none is known: the lobby
    /// is being read, or the client is not read (another system, or reading off: then the tribes come only as the tavern
    /// shows them).
    /// </summary>
    public string LobbyWaitText { get => _lobbyWaitText; private set => Set(ref _lobbyWaitText, value); }

    /// <summary>The lobby's players with the public leaderboard's rating; shown only while the opponents' MMR setting is on.</summary>
    public IReadOnlyList<LobbyRating> LobbyRatings => _lobbyRatings;

    /// <summary>The ratings block shows: the opponents' MMR setting is on and the lobby has opponents.</summary>
    public bool ShowLobbyRatings { get => _showLobbyRatings; private set => Set(ref _showLobbyRatings, value); }

    /// <summary>
    /// In place of the ratings: the opponents' MMR setting is off (its default, docs/bg-opponent-mmr.md) and the lobby has
    /// opponents, so the block says so with a button that turns it on.
    /// </summary>
    public bool ShowLobbyRatingsOff { get => _showLobbyRatingsOff; private set => Set(ref _showLobbyRatingsOff, value); }

    /// <summary>Turns the opponents' MMR setting on from the panel; Settings -> Overlay turns it off again.</summary>
    public RelayCommand TurnOnLobbyRatings => _turnOnLobbyRatings ??= new RelayCommand(_ =>
    {
        if (_lobbySettings is { ShowBgOpponentMmr: false } settings)
        {
            settings.ShowBgOpponentMmr = true;
            BgHubChanged?.Invoke();
        }
    });

    /// <summary>This lobby's tribes, in the game's order.</summary>
    public IReadOnlyList<LobbyTribe> LobbyTribes { get => _lobbyTribes; private set => Set(ref _lobbyTribes, value); }

    /// <summary>The season's tribes this lobby lacks; empty until the game tells the lobby.</summary>
    public IReadOnlyList<LobbyTribe> LobbyMissingTribes { get => _lobbyMissingTribes; private set => Set(ref _lobbyMissingTribes, value); }

    /// <summary>The lobby's tribes are only those seen in the tavern so far.</summary>
    public bool LobbyTribesGuessed { get => _lobbyTribesGuessed; private set => Set(ref _lobbyTribesGuessed, value); }

    /// <summary>The session's first rating ("6,751"); "—" without one.</summary>
    public string LobbyMmrStart { get => _lobbyMmrStart; private set => Set(ref _lobbyMmrStart, value); }

    /// <summary>The rating now ("6,779"); "—" while none is known.</summary>
    public string LobbyMmrNow { get => _lobbyMmrNow; private set => Set(ref _lobbyMmrNow, value); }

    /// <summary>"+28" / "−12" since the session's start; empty without a change.</summary>
    public string LobbyMmrDelta { get => _lobbyMmrDelta; private set => Set(ref _lobbyMmrDelta, value); }

    /// <summary>The number behind <see cref="LobbyMmrDelta"/>, for its colour.</summary>
    public int LobbyMmrDeltaValue { get => _lobbyMmrDeltaValue; private set => Set(ref _lobbyMmrDeltaValue, value); }

    /// <summary>The session has a start of its own (Solo): the "Start" cell shows. Duos has none.</summary>
    public bool LobbyHasStart { get => _lobbyHasStart; private set => Set(ref _lobbyHasStart, value); }

    /// <summary>At least one of <see cref="LobbyGames"/> knows its rating change: the MMR column shows only then.</summary>
    public bool LobbyGamesHaveMmr { get => _lobbyGamesHaveMmr; private set => Set(ref _lobbyGamesHaveMmr, value); }

    /// <summary>The latest <see cref="LobbyGameCount"/> games of the mode in play (Solo or Duos), newest first.</summary>
    public IReadOnlyList<LobbyGame> LobbyGames { get => _lobbyGames; private set => Set(ref _lobbyGames, value); }

    /// <summary>
    /// The open panel would lie on the leaderboard (left of it are (width - 4/3 height) / 2 units: none on 4:3, too few on
    /// 16:10) or reach the counters under it (an overlay scale above about 1.47). The surface is in overlay units, 1080 /
    /// overlay scale high; unknown (0), the panel stays open.
    /// </summary>
    public static bool LobbyFoldsByDefault(double surfaceWidth, double surfaceHeight) =>
        surfaceWidth > 0 && surfaceHeight > 0
        && (LeaderboardGeometry.Left(surfaceWidth, surfaceHeight) < (LobbySpotLeft * surfaceHeight / 1080) + LobbyWidth
            || surfaceHeight < (LobbySpotTop * surfaceHeight / 1080) + LobbyOpenHeight + LobbyBottomRoom);

    /// <summary>
    /// The player's latest Battlegrounds games from the history, newest first: the hosts read them off the UI thread at
    /// start and after the history changes. Only <see cref="GameRecord.Mode"/>, hero, place and ratings are used.
    /// </summary>
    public void SetRecentBattlegrounds(IReadOnlyList<GameRecord> games)
    {
        _recentGames = games;
        _fingerprints.Remove(nameof(LobbyGames));
        RebuildLobbyGames(_bg?.IsDuos ?? false);
    }

    /// <summary>Every snapshot: whether the panel shows, its fold, and its four blocks.</summary>
    private void UpdateBgLobby(BattlegroundsView? view, LiveSnapshot snapshot, AppSettings settings)
    {
        _lobbySettings = settings;
        FoldLobbyByDefault();
        LobbyToggleTip = Loc.T(LobbyCollapsed ? "Overlay.BgLobby.Expand" : "Overlay.BgLobby.Collapse");
        ShowBgLobby = PastHeroPick(view) && settings.ShowBgLobbyPanel;
        LobbyWaitText = Loc.T(!GameMemorySupported ? "Overlay.Bar.LobbyUnsupported" : settings.ReadGameMemory ? "Overlay.Bar.ReadingLobby" : "Overlay.Bar.LobbyReadingOff");
        if (view is null)
        {
            return;
        }

        UpdateLobbyRatings(view, snapshot, settings);
        UpdateLobbyTribes(view);
        UpdateLobbyMmr(view, snapshot);
        RebuildLobbyGames(view.IsDuos);
    }

    /// <summary>Without the player's choice the panel folds where it would lie on the leaderboard; on each update and resize.</summary>
    private void FoldLobbyByDefault()
    {
        if (_lobbySettings is { } settings)
        {
            LobbyCollapsed = settings.BgLobbyCollapsed ?? LobbyFoldsByDefault(_surfaceWidth, _surfaceHeight);
        }
    }

    /// <summary>
    /// The ratings of Blizzard's public leaderboard for the lobby's players (docs/bg-opponent-mmr.md), only while its
    /// setting is on: with it off the session gives no names or ratings and the block hides. The player's own line
    /// carries their own rating, read from the client: where it is not read, "—" and why, never a "…" that waits forever.
    /// </summary>
    private void UpdateLobbyRatings(BattlegroundsView view, LiveSnapshot snapshot, AppSettings settings)
    {
        var rows = new List<LobbyRating>();
        if (settings.ShowBgOpponentMmr && view.Opponents.Count > 0)
        {
            foreach (var o in view.Opponents)
            {
                var named = o.PlayerName is { Length: > 0 };
                var (value, tip) = MmrText(o.Mmr);
                rows.Add(new LobbyRating(o.Place, named ? o.PlayerName! : o.HeroName, named, value, tip, o.Dead, You: false));
            }

            var own = snapshot.Rating is null ? 0 : view.IsDuos ? snapshot.Rating.Duos : snapshot.Rating.Solo;
            var (ownValue, ownTip) = own > 0 ? (own.ToString("N0", CultureInfo.CurrentCulture), string.Empty)
                : !GameMemorySupported ? ("—", Loc.T("Overlay.BgHub.Mmr.UnsupportedTip"))
                : !settings.ReadGameMemory ? ("—", Loc.T("Overlay.Bar.LobbyReadingOff"))
                : (Unrated, string.Empty);
            rows.Add(new LobbyRating(view.Place, Loc.T("Overlay.BgHub.You"), true, ownValue, ownTip, view.Health <= 0, You: true));
        }

        var ordered = rows.OrderBy(r => Places.SortKey(r.Place)).Select((r, i) => r with { Shaded = i % 2 == 1 }).ToList();
        Replace(nameof(LobbyRatings), ordered, r => $"{r.Place}{r.Name}{r.Value}{r.Tip}{r.Dead}", () => Sync(ref _lobbyRatings, nameof(LobbyRatings), ordered));
        ShowLobbyRatings = ordered.Count > 0;
        ShowLobbyRatingsOff = !settings.ShowBgOpponentMmr && view.Opponents.Count > 0;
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
    private void UpdateLobbyTribes(BattlegroundsView view)
    {
        var races = view.Races;
        var confirmed = view.RacesConfirmed && races.Count > 0;
        var season = SeasonTribes(_cards);
        string[] inputs = [.. races, confirmed ? "confirmed" : "guessed", .. season, _locale];
        Replace(nameof(LobbyTribes), inputs, r => r, () =>
        {
            LobbyTribes = races.Select(r => new LobbyTribe(r, ToTribeIcon(r).Plural, Missing: false, Guessed: !confirmed)).ToList();
            LobbyMissingTribes = confirmed
                ? season.Where(r => !races.Contains(r)).Select(r => new LobbyTribe(r, ToTribeIcon(r).Plural, Missing: true, Guessed: false)).ToList()
                : [];
            LobbyTribesGuessed = !confirmed && races.Count > 0;
        });
    }

    /// <summary>
    /// The session's MMR as the session panel reads it: now is the client's rating of the mode in play, the start the
    /// session's first Solo rating; Duos has no start of its own.
    /// </summary>
    private void UpdateLobbyMmr(BattlegroundsView view, LiveSnapshot snapshot)
    {
        var session = snapshot.Session;
        var now = snapshot.Rating is null ? 0 : view.IsDuos ? snapshot.Rating.Duos : snapshot.Rating.Solo;
        if (now <= 0 && !view.IsDuos)
        {
            now = session.CurrentRating ?? 0;
        }

        var start = view.IsDuos ? null : session.StartRating;
        LobbyHasStart = !view.IsDuos;
        LobbyMmrStart = start is { } s ? s.ToString("N0", CultureInfo.CurrentCulture) : "—";
        LobbyMmrNow = now > 0 ? now.ToString("N0", CultureInfo.CurrentCulture) : "—";
        var delta = start is { } from && now > 0 ? now - from : 0;
        LobbyMmrDeltaValue = delta;
        LobbyMmrDelta = Signed(delta);
    }

    /// <summary>The latest games of the mode in play, rebuilt when the games, the mode or the card data change.</summary>
    private void RebuildLobbyGames(bool duos)
    {
        var mode = duos ? "Duos" : "Battlegrounds";
        var games = _recentGames.Where(g => g.Mode == mode && g.Placement > 0).Take(LobbyGameCount).ToList();
        // A language switch clears the fingerprints (OnLanguageChanged), so the places are worded again.
        string[] inputs = [mode, _locale, .. games.Select(g => $"{g.Key}{g.Placement}{g.RatingDelta}{g.HeroCardId}")];
        Replace(nameof(LobbyGames), inputs, k => k, () =>
        {
            var cut = duos ? 2 : 4;
            LobbyGamesHaveMmr = games.Exists(g => g.RatingDelta is not null);
            LobbyGames = games.Select((g, i) => new LobbyGame(g.HeroCardId, g.HeroCardId.Length > 0 ? _cards.NameOf(g.HeroCardId) : "—", g.Placement, Ordinal(g.Placement),
                g.Placement <= cut, g.RatingDelta is { } d ? Signed(d) is { Length: > 0 } text ? text : "0" : "—", g.RatingDelta ?? 0) { Shaded = i % 2 == 1, ShowsMmr = LobbyGamesHaveMmr }).ToList();
        });
    }

    private static string Signed(int value) => value > 0 ? $"+{value}" : value < 0 ? $"−{-value}" : string.Empty;

    /// <summary><paramref name="row"/> with the main tribe of <paramref name="board"/> (none for an empty board).</summary>
    private LobbyRow WithMainTribe(LobbyRow row, IReadOnlyList<BgMinion> board, IReadOnlyList<string> lobby) =>
        MainTribe(board, lobby) is { } main ? row with { Tribe = main.Tribe, TribeCount = main.Count, BoardCount = board.Count } : row with { BoardCount = board.Count };

    /// <summary>
    /// The tribe most minions of <paramref name="board"/> have, and how many: a minion of every tribe (amalgam) adds one
    /// to each tribe the other minions have, and a tie goes to the tribe listed first in the lobby. Null for an empty
    /// board or one with no tribe besides amalgams.
    /// </summary>
    private (TribeIcon Tribe, int Count)? MainTribe(IReadOnlyList<BgMinion> board, IReadOnlyList<string> lobby)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var amalgams = 0;
        foreach (var minion in board)
        {
            var races = _cards.Get(minion.CardId)?.Races ?? [];
            if (races.Contains("ALL"))
            {
                amalgams++;
                continue;
            }

            foreach (var race in races.Distinct())
            {
                counts[race] = counts.GetValueOrDefault(race) + 1;
            }
        }

        // Ties: lobby tribes in the lobby's order, then any other tribe by name.
        var best = counts
            .OrderByDescending(c => c.Value)
            .ThenBy(c => LobbyOrder(c.Key))
            .ThenBy(c => c.Key, StringComparer.Ordinal)
            .FirstOrDefault();
        return best.Key is { } main ? (ToTribeIcon(main), best.Value + amalgams) : null;

        int LobbyOrder(string tribe)
        {
            for (var i = 0; i < lobby.Count; i++)
            {
                if (lobby[i] == tribe)
                {
                    return i;
                }
            }

            return int.MaxValue;
        }
    }

    /// <summary>
    /// A tribe in words: the game's name for one minion, and the plural for a count of them (the
    /// <c>Overlay.LeaderboardBadge.Tribe.*</c> keys; a tribe without one falls back to the singular).
    /// </summary>
    private TribeIcon ToTribeIcon(string race)
    {
        var name = Races.Display(race, _locale);
        return new TribeIcon(race, name, Loc.Or("Overlay.LeaderboardBadge.Tribe." + race, name));
    }
}
