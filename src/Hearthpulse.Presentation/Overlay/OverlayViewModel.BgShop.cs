using System.Globalization;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The tavern row (panel <c>tavern-row</c>, design sections 6 and 11): a capsule of marks over each minion worth one and
/// a gold ring around a minion that makes a triple; while the Timewarped tavern is open, a tier medal over each of its
/// options instead, or one line saying why there are none. Every card has a slot one step of the row wide, centred the
/// way the game centres its cards.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>The triple ring's width: the minion's oval and the game's own glow around it.</summary>
    public const double TripleGlowWidth = 148;

    /// <summary>The triple ring's height.</summary>
    public const double TripleGlowHeight = 188;

    /// <summary>How far under the capsules' top the ring starts: the minion's top edge.</summary>
    public const double TripleGlowTop = 50;

    private IReadOnlyList<ShopGlow> _shopGlows = [];
    private IReadOnlyList<TimewarpMark> _timewarpMarks = [];
    private string _timewarpState = string.Empty;

    /// <summary>A ring around each minion of the tavern (frozen or not) whose purchase makes a triple.</summary>
    public IReadOnlyList<ShopGlow> ShopGlows { get => _shopGlows; private set => Set(ref _shopGlows, value); }

    /// <summary>A tier medal over each option of the open Timewarped tavern; none while <see cref="TimewarpState"/> says why.</summary>
    public IReadOnlyList<TimewarpMark> TimewarpMarks { get => _timewarpMarks; private set => Set(ref _timewarpMarks, value); }

    /// <summary>Why the open Timewarped tavern has no letters (the pool not set up, offline, not published...); empty otherwise.</summary>
    public string TimewarpState { get => _timewarpState; private set => Set(ref _timewarpState, value); }

    /// <summary>The open choice is the Timewarped tavern's: its options lie on the tavern's own spots.</summary>
    private static bool TimewarpOffered(BattlegroundsView? view) =>
        view is { DiscoverOptions.Count: > 0 } && BgTimewarp.IsTavern(view.DiscoverSourceCardId);

    /// <summary>
    /// The left edge of a box <paramref name="width"/> wide centred on card <paramref name="slot"/> of
    /// <paramref name="count"/> in the tavern row, in the row's units.
    /// </summary>
    private static double ShopSlotLeft(int slot, int count, double width) =>
        ShopRowCenter + ((slot - ((count - 1) / 2.0)) * ShopMinionPitch) - (width / 2);

    private void UpdateBgShop(BattlegroundsView view, bool highlight, string mode)
    {
        var timewarp = TimewarpOffered(view);
        var shopSize = view.Shop.Count;
        IReadOnlyList<ShopPick> advice = timewarp ? [] : view.ShopAdvice;
        var tribe = SynergyTribe(view.Board);
        Replace(nameof(ShopBadges), advice, s => $"{mode}{shopSize}{tribe}{s.Slot}{s.Score}{s.Best}{s.Reason}{s.Placement:0.000}", () => ShopBadges =
            [.. advice.Select(s => Capsule(s, shopSize, tribe, highlight)).OfType<ShopBadge>()]);
        Replace(nameof(ShopGlows), advice, s => $"{shopSize}{s.Slot}{s.Reason}", () => ShopGlows =
            [.. advice.Where(s => s.Reason.Split(" · ").Contains("Triple")).Select(s => new ShopGlow(ShopSlotLeft(s.Slot, shopSize, TripleGlowWidth)))]);
        UpdateTimewarpMarks(view, timewarp, highlight, mode);
    }

    /// <summary>
    /// The board's main tribe as the advisor counts it for "Board synergy": the race most minions share, amalgams aside,
    /// a tie to the minion further left. Null on an empty board or one without tribes.
    /// </summary>
    private string? SynergyTribe(IReadOnlyList<BgMinion> board) => board
        .SelectMany(m => _cards.Get(m.CardId)?.Races ?? [])
        .Where(r => r != "ALL")
        .GroupBy(r => r).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();

    /// <summary>
    /// The capsule of one minion: its copies as dots, the board's tribe for a synergy, the flexed arm for the best stats,
    /// the buyers' place, the star of the best buy. Null when there is nothing to show, or in "Mark the best" when it is
    /// neither the best buy nor a strong one.
    /// </summary>
    private static ShopBadge? Capsule(ShopPick pick, int shopSize, string? tribe, bool highlight)
    {
        var tags = pick.Reason.Split(" · ");
        var copies = tags.Contains("Triple") ? 2 : tags.Contains("Pair") ? 1 : 0;
        var synergy = tags.Contains("Board synergy") && BgIconSet.Tribe(tribe) is not null ? tribe! : string.Empty;
        var bestStats = highlight && tags.Contains("Best stats available");
        var best = highlight && pick.Best;
        var place = pick.Placement is { } p ? p.ToString("0.00", CultureInfo.CurrentCulture) : string.Empty;
        if ((copies == 0 && synergy.Length == 0 && !bestStats && !best && place.Length == 0) || (highlight && !pick.Best && pick.Score < StrongPick))
        {
            return null;
        }

        var tip = new List<string>();
        var words = new List<string>();
        if (best)
        {
            words.Add(Loc.T("Overlay.BgPicks.BestTip"));
        }

        if (copies > 0)
        {
            tip.Add(Loc.T(copies == 2 ? "Overlay.BgPicks.TripleTip" : "Overlay.BgPicks.PairTip"));
            words.Add(Loc.T(copies == 2 ? "Overlay.Tag.Triple" : "Overlay.Tag.Pair"));
        }

        if (synergy.Length > 0)
        {
            tip.Add(Loc.F("Overlay.BgPicks.SynergyTip", BgIconSet.Name("tribe", synergy)));
            words.Add(Loc.T("Overlay.Tag.BoardSynergy"));
        }

        if (bestStats)
        {
            tip.Add(Loc.T("Overlay.BgPicks.BestStatsTip"));
            words.Add(Loc.T("Overlay.Tag.BestStats"));
        }

        if (best)
        {
            tip.Add(Loc.T("Overlay.BgPicks.BestTip"));
        }

        if (place.Length > 0)
        {
            tip.Add(Loc.F("Overlay.BgPicks.PlacementTip", place));
            words.Add(place);
        }

        return new ShopBadge(ShopSlotLeft(pick.Slot, shopSize, ShopMinionPitch), copies, synergy, bestStats, best, place)
        {
            Tip = string.Join('\n', tip),
            Label = string.Join(" · ", words),
        };
    }

    /// <summary>
    /// The medals over the open Timewarped tavern: each option's letter in its slot of the tavern row, from the pool's
    /// numbers for the player's board tribe; "no data" on every option before (or without) the numbers; none and one line
    /// of the reason while the numbers are not there to show.
    /// </summary>
    private void UpdateTimewarpMarks(BattlegroundsView view, bool open, bool highlight, string mode)
    {
        var numbers = view.Timewarp;
        TimewarpState = open && numbers is { State: not OwnStatsState.Ok } ? StateLine(numbers.State) : string.Empty;
        var known = numbers is { State: OwnStatsState.Ok, Offer.Count: > 0 };
        IReadOnlyList<BgTimewarpCard> offer = !open || TimewarpState.Length > 0 ? []
            : known ? [.. numbers!.Offer.Where(c => c.Slot >= 0)]
            : [.. view.DiscoverOptions.Select((o, i) => new BgTimewarpCard(o.CardId, o.Name, o.TechLevel, i, null, null, null, 0, false, false))];
        var count = view.DiscoverOptions.Count;
        var best = highlight ? view.DiscoverAdvice.Where(d => d.Best).Select(d => d.Slot).DefaultIfEmpty(-1).First() : -1;
        Replace(nameof(TimewarpMarks), offer, c => $"{mode}{count}{best}{known}{c.Slot}{c.Letter}{c.Placement:0.000}{c.Games}{c.Rankable}{c.AllTribes}", () => TimewarpMarks =
            [.. offer.Select(c => Mark(c, count, known, c.Slot == best))]);
    }

    private static TimewarpMark Mark(BgTimewarpCard card, int count, bool known, bool best)
    {
        var left = ShopSlotLeft(card.Slot, count, ShopMinionPitch);
        if (card is { Letter: { Length: > 0 } letter, Placement: { } mean })
        {
            var place = mean.ToString("0.00", CultureInfo.CurrentCulture);
            var tip = new[]
            {
                Loc.F("Overlay.BgPicks.PlaceTipPlain", letter, place) + (card.Games > 0 ? " · " + Loc.P("Overlay.Source.Games", card.Games) : string.Empty),
                card.AllTribes ? Loc.T("Overlay.BgPicks.TimewarpAllTribes") : string.Empty,
                card.Rankable ? string.Empty : Loc.T("Overlay.BgPicks.TimewarpRough"),
                Loc.T("Overlay.Source.Pool"),
            };
            return new TimewarpMark(left, letter, place, card.AllTribes, !card.Rankable, best) { Tip = string.Join('\n', tip.Where(l => l.Length > 0)) };
        }

        return known
            ? new TimewarpMark(left, string.Empty, Loc.T("Overlay.BgPicks.FewData"), false, false, best) { Tip = Loc.T("Overlay.BgPicks.TimewarpFew") }
            : new TimewarpMark(left, string.Empty, Loc.T("Overlay.Badge.NoData"), false, false, best) { Tip = Loc.T("Overlay.BgPicks.TimewarpNoData") };
    }

    /// <summary>The reason the Timewarped tavern's letters are missing, as one line over the row.</summary>
    private static string StateLine(OwnStatsState state) => state switch
    {
        OwnStatsState.NotConfigured => Loc.T("Overlay.BgPicks.State.NotConfigured"),
        OwnStatsState.Offline => Loc.T("Overlay.BgPicks.State.Offline"),
        OwnStatsState.NotPublished => Loc.T("Overlay.BgPicks.State.NotPublished"),
        OwnStatsState.Rebuilding => Loc.T("Overlay.BgPicks.State.Rebuilding"),
        OwnStatsState.NoWindow => Loc.T("Overlay.BgPicks.State.NoWindow"),
        OwnStatsState.Unsupported => Loc.T("Overlay.BgPicks.State.Unsupported"),
        _ => string.Empty,
    };
}
