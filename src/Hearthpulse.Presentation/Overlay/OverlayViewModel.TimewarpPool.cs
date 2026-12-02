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
/// The Timewarped cards of this game's pool ("bg-timewarp-pool", at the left edge): one tier at a time (3 or 5; the tier
/// of the Timewarped tavern's last offer), each card with its tier letter and mean place for the player's board from the
/// Hearthpulse pool, best first; the letters too wide to rank by and the cards with too few games under "Not enough
/// data". Without the pool's numbers the cards are listed by name under one line that says why. Shown in a game whose
/// tavern has Timewarped cards; folded to a tab by default where the open list would lie on the leaderboard.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>The fewest letters the first word most Timewarped names share must have to be dropped from the rows.</summary>
    internal const int SharedWordMinLength = 5;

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
    private SyncList<TierButton> _timewarpTiers = new();
    private IReadOnlyList<TimewarpRow> _timewarpRows = [];
    private IReadOnlyList<TimewarpRow> _timewarpFewRows = [];
    private IReadOnlyList<BgTimewarpCard>? _timewarpPool;
    private BattlegroundsView? _timewarpView;
    private AppSettings? _timewarpSettings;
    private int _timewarpTier;
    private string _timewarpOffer = string.Empty;
    private RelayCommand? _selectTimewarpTier;
    private RelayCommand? _toggleTimewarp;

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

    /// <summary>The cards of the tier on show whose letter ranks them, best place first; by name without the pool's numbers.</summary>
    public IReadOnlyList<TimewarpRow> TimewarpRows { get => _timewarpRows; private set => Set(ref _timewarpRows, value); }

    /// <summary>
    /// Under "Not enough data": the cards of the tier on show whose letter is too wide to rank by (dimmed, by place), then
    /// those with too few games for a letter (by name).
    /// </summary>
    public IReadOnlyList<TimewarpRow> TimewarpFewRows { get => _timewarpFewRows; private set => Set(ref _timewarpFewRows, value); }

    /// <summary>Shows the Timewarped cards of a tier (its number as parameter).</summary>
    public RelayCommand SelectTimewarpTier => _selectTimewarpTier ??= new RelayCommand(p =>
    {
        _timewarpTier = Convert.ToInt32(p, CultureInfo.InvariantCulture);
        _timewarpPool = null;
        RebuildTimewarp();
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
            // A new game starts at the default tier.
            _timewarpTier = 0;
            _timewarpOffer = string.Empty;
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
        var key = string.Join('|', timewarp.State, timewarp.Table?.Key ?? "-", offer, _timewarpTier);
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
        _fingerprints["Timewarp"] = string.Join('|', timewarp.State, timewarp.Table?.Key ?? "-", offer, _timewarpTier);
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

        var shared = SharedFirstWord(timewarp.Pool.Select(c => c.Name));
        var inShop = timewarp.Offer.Select(c => c.CardId).ToHashSet(StringComparer.Ordinal);
        var cards = timewarp.Pool.Where(c => c.Tier == _timewarpTier).ToList();
        var byName = StringComparer.Create(CultureInfo.CurrentCulture, ignoreCase: true);
        if (graded)
        {
            // The ranked letters by place, so the medals' colours split the list; a letter too wide to rank by goes under
            // "Not enough data", dimmed and by place, before the cards without one.
            var lettered = cards.Where(c => c.Letter is { Length: > 0 }).OrderBy(c => c.Placement ?? double.MaxValue).ThenBy(c => c.Name, byName).ToList();
            TimewarpRows = lettered.Where(c => c.Rankable).Select(c => Row(c, graded: true)).ToList();
            TimewarpFewRows = lettered.Where(c => !c.Rankable)
                .Concat(cards.Where(c => c.Letter is not { Length: > 0 }).OrderBy(c => c.Name, byName))
                .Select(c => Row(c, graded: true)).ToList();
        }
        else
        {
            TimewarpRows = cards.OrderBy(c => c.Name, byName).Select(c => Row(c, graded: false)).ToList();
            TimewarpFewRows = [];
        }

        TimewarpRow Row(BgTimewarpCard card, bool graded)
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
                WithoutSharedWord(card.Name, shared),
                card.Name,
                lettered ? card.Letter! : string.Empty,
                lettered ? place : few,
                lettered ? place : graded ? "–" : string.Empty,
                graded,
                lettered && !card.Rankable,
                allBoards ? Loc.T("Overlay.Timewarp.AllBoards") : string.Empty,
                _cards.Get(card.CardId)?.Races.FirstOrDefault() ?? string.Empty,
                inShop.Contains(card.CardId),
                string.Join('\n', lines));
        }
    }

    /// <summary>
    /// The first word most Timewarped names share ("Timewarped", "Хрономальн" of "Хрономальный/-ая/-ое"): the prefix of
    /// at least <see cref="SharedWordMinLength"/> letters that starts the first word of more than half the names of two
    /// words or more, grown while all of those still share it; else empty. A name that does not start with it (another
    /// card of the tavern) keeps its words and does not stop the others from losing theirs.
    /// </summary>
    internal static string SharedFirstWord(IEnumerable<string> names)
    {
        var firstWords = names.Select(n => n.IndexOf(' ', StringComparison.Ordinal) is var space and > 0 ? n[..space] : null).OfType<string>().ToList();
        var best = firstWords.Where(w => w.Length >= SharedWordMinLength)
            .GroupBy(w => w[..SharedWordMinLength], StringComparer.Ordinal)
            .MaxBy(g => g.Count());
        if (best is null || best.Count() * 2 <= firstWords.Count)
        {
            return string.Empty;
        }

        var words = best.ToList();
        var shared = best.Key;
        while (words.TrueForAll(w => w.Length > shared.Length && w[shared.Length] == words[0][shared.Length]))
        {
            shared = words[0][..(shared.Length + 1)];
        }

        return shared;
    }

    /// <summary>The name without its first word when that word starts with <paramref name="shared"/>; the name as it is otherwise.</summary>
    internal static string WithoutSharedWord(string name, string shared)
    {
        var space = name.IndexOf(' ', StringComparison.Ordinal);
        return shared.Length > 0 && space >= shared.Length && name.StartsWith(shared, StringComparison.Ordinal) ? name[(space + 1)..].TrimStart() : name;
    }
}
