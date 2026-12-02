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
/// The Timewarped cards of this game's pool ("bg-timewarp-pool", left of the leaderboard): one tier at a time (3 or 5;
/// the tier of the Timewarped tavern's last offer), each card with its tier letter and mean place for the player's
/// board from the Hearthpulse pool, best first, then the cards with too few games. Without the pool's numbers the
/// cards are listed by name under one line that says why. Shown in a game whose tavern has Timewarped cards.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>The fewest letters the first word every Timewarped name shares must have to be dropped from the rows.</summary>
    internal const int SharedWordMinLength = 5;

    private bool _showTimewarpPool;
    private bool _timewarpCollapsed;
    private string _timewarpBoard = string.Empty;
    private string _timewarpBoardTribe = string.Empty;
    private string _timewarpState = string.Empty;
    private string _timewarpSource = string.Empty;
    private SyncList<TierButton> _timewarpTiers = new();
    private IReadOnlyList<TimewarpRow> _timewarpRows = [];
    private IReadOnlyList<TimewarpRow> _timewarpFewRows = [];
    private IReadOnlyList<BgTimewarpCard>? _timewarpPool;
    private BattlegroundsView? _timewarpView;
    private int _timewarpTier;
    private string _timewarpOffer = string.Empty;
    private RelayCommand? _selectTimewarpTier;
    private RelayCommand? _toggleTimewarp;

    /// <summary>The panel shows: a Battlegrounds game past the hero pick whose pool has Timewarped cards, and its setting on.</summary>
    public bool ShowTimewarpPool { get => _showTimewarpPool; private set => Set(ref _showTimewarpPool, value); }

    /// <summary>Only the panel's header shows (its chevron); kept while the app runs.</summary>
    public bool TimewarpCollapsed
    {
        get => _timewarpCollapsed;
        private set
        {
            if (Set(ref _timewarpCollapsed, value))
            {
                Raise(nameof(TimewarpToggleGlyph));
                Raise(nameof(TimewarpToggleTip));
            }
        }
    }

    /// <summary>The chevron: up (collapse) while the list shows, down (expand) when collapsed.</summary>
    public string TimewarpToggleGlyph => TimewarpCollapsed ? "\U000F0140" : "\U000F0143";

    public string TimewarpToggleTip => Loc.T(TimewarpCollapsed ? "Overlay.Timewarp.Expand" : "Overlay.Browser.Collapse");

    /// <summary>"Your board: Elementals", "Your board: mixed" or "Empty board — tiers for all boards".</summary>
    public string TimewarpBoard { get => _timewarpBoard; private set => Set(ref _timewarpBoard, value); }

    /// <summary>The board's tribe key for its glyph (MIXED for a mixed board); empty for an empty board.</summary>
    public string TimewarpBoardTribe { get => _timewarpBoardTribe; private set => Set(ref _timewarpBoardTribe, value); }

    /// <summary>Why the letters are missing (no pool set up, offline, nothing published yet…); empty while the pool's numbers are in.</summary>
    public string TimewarpState { get => _timewarpState; private set => Set(ref _timewarpState, value); }

    /// <summary>Where the numbers come from ("Hearthpulse stats pool"); empty without numbers.</summary>
    public string TimewarpSource { get => _timewarpSource; private set => Set(ref _timewarpSource, value); }

    /// <summary>The tiers that have Timewarped cards (3 and 5), the one on show selected.</summary>
    public IReadOnlyList<TierButton> TimewarpTiers => _timewarpTiers;

    /// <summary>The cards of the tier on show with a letter, best place first (a wide interval after the rest); by name without the pool's numbers.</summary>
    public IReadOnlyList<TimewarpRow> TimewarpRows { get => _timewarpRows; private set => Set(ref _timewarpRows, value); }

    /// <summary>The cards of the tier on show with too few games for a letter, by name, under "Not enough data".</summary>
    public IReadOnlyList<TimewarpRow> TimewarpFewRows { get => _timewarpFewRows; private set => Set(ref _timewarpFewRows, value); }

    /// <summary>Shows the Timewarped cards of a tier (its number as parameter).</summary>
    public RelayCommand SelectTimewarpTier => _selectTimewarpTier ??= new RelayCommand(p =>
    {
        _timewarpTier = Convert.ToInt32(p, CultureInfo.InvariantCulture);
        _timewarpPool = null;
        RebuildTimewarp();
    });

    /// <summary>Collapses the panel to its header, or opens it again.</summary>
    public RelayCommand ToggleTimewarp => _toggleTimewarp ??= new RelayCommand(_ => TimewarpCollapsed = !TimewarpCollapsed);

    private void UpdateTimewarpPool(BattlegroundsView? view, AppSettings settings)
    {
        var timewarp = view is { IsHeroSelection: false } ? view.Timewarp : null;
        ShowTimewarpPool = settings.ShowTimewarpPool && timewarp is { Pool.Count: > 0 };
        if (view is null)
        {
            // A new game starts at the default tier.
            _timewarpTier = 0;
            _timewarpOffer = string.Empty;
        }

        _timewarpView = ShowTimewarpPool ? view : null;
        RebuildTimewarp();
    }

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
        Sync(ref _timewarpTiers, nameof(TimewarpTiers), tiers
            .Select(t => new TierButton(t, IsCurrent: false, IsSelected: t == _timewarpTier, Locked: false) { Name = Loc.F("Overlay.Browser.Title", t) })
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
            // The rankable letters by place, then those whose interval is too wide to rank by.
            TimewarpRows = cards.Where(c => c.Letter is { Length: > 0 })
                .OrderBy(c => !c.Rankable).ThenBy(c => c.Placement ?? double.MaxValue).ThenBy(c => c.Name, byName)
                .Select(c => Row(c, graded: true)).ToList();
            TimewarpFewRows = cards.Where(c => c.Letter is not { Length: > 0 }).OrderBy(c => c.Name, byName).Select(c => Row(c, graded: true)).ToList();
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
            var lines = new List<string>();
            if (inShop.Contains(card.CardId))
            {
                lines.Add(Loc.T("Overlay.Timewarp.InShop"));
            }

            if (lettered)
            {
                lines.Add(string.Join(" · ", new[] { card.Letter!, Loc.F("Overlay.Timewarp.Place", place), games }.Where(s => s.Length > 0)));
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

    /// <summary>The line in place of the letters while the pool's numbers are not in, by the state of the pool's answer.</summary>
    private static string TimewarpStateText(OwnStatsState state) => state switch
    {
        OwnStatsState.Ok => string.Empty,
        OwnStatsState.NotConfigured => Loc.T("Overlay.Timewarp.NotConfigured"),
        OwnStatsState.Offline => Loc.T("Overlay.Timewarp.Offline"),
        OwnStatsState.NotPublished => Loc.T("Overlay.Timewarp.NoStats"),
        OwnStatsState.Rebuilding => Loc.T("Overlay.Timewarp.Rebuilding"),
        OwnStatsState.NoWindow => Loc.T("Overlay.Timewarp.NoWindow"),
        _ => Loc.T("Overlay.Timewarp.Unsupported"),
    };

    /// <summary>
    /// The first word the Timewarped names share ("Timewarped", "Хрономальн" of "Хрономальный/-ая/-ое"): the longest
    /// prefix of the names' first words, if it has at least <see cref="SharedWordMinLength"/> letters; else empty. A name
    /// of one word has nothing to drop and does not count.
    /// </summary>
    internal static string SharedFirstWord(IEnumerable<string> names)
    {
        string? shared = null;
        foreach (var name in names)
        {
            var space = name.IndexOf(' ', StringComparison.Ordinal);
            if (space <= 0)
            {
                continue;
            }

            var length = 0;
            shared ??= name[..space];
            while (length < shared.Length && length < space && shared[length] == name[length])
            {
                length++;
            }

            shared = shared[..length];
            if (shared.Length < SharedWordMinLength)
            {
                return string.Empty;
            }
        }

        return shared ?? string.Empty;
    }

    /// <summary>The name without its first word when that word starts with <paramref name="shared"/>; the name as it is otherwise.</summary>
    internal static string WithoutSharedWord(string name, string shared)
    {
        var space = name.IndexOf(' ', StringComparison.Ordinal);
        return shared.Length > 0 && space >= shared.Length && name.StartsWith(shared, StringComparison.Ordinal) ? name[(space + 1)..].TrimStart() : name;
    }
}
