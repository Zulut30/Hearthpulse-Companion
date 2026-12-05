using System.Globalization;
using Hearthpulse.Core;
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
/// a gold frame round a minion that makes a triple and corner brackets round a pinned strategy's minion; while the Timewarped tavern is open, a tier medal over each of its
/// options instead, or one line saying why there are none. Every card has a slot one step of the row wide, centred the
/// way the game centres its cards.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>The width of a tavern minion's frame box (<see cref="ShopGlow"/>): the whole card and the game's own glow around it.</summary>
    public const double TripleGlowWidth = 148;

    /// <summary>The height of a tavern minion's frame box.</summary>
    public const double TripleGlowHeight = 188;

    /// <summary>How far under the capsules' top the frame box starts: the minion's top edge.</summary>
    public const double TripleGlowTop = 50;

    private IReadOnlyList<ShopGlow> _shopGlows = [];
    private IReadOnlyList<TimewarpMark> _timewarpMarks = [];
    private string _timewarpOfferState = string.Empty;
    private bool _tripleGlow = true;
    private double _tavernRowWidth = ShopRowWidth;
    private double _tavernRowZoom = 1;
    private double _tavernMarkZoom = 1;

    /// <summary>The least width of the tavern row's panel, in surface units: <see cref="ShopRowWidth"/> on screen at any overlay scale.</summary>
    public double TavernRowWidth { get => _tavernRowWidth; private set => Set(ref _tavernRowWidth, value); }

    /// <summary>
    /// What the tavern row is scaled by: it undoes the overlay scale, so its slots and frames keep the game's own step and
    /// size whatever the player's overlay scale is (the row is in screen units, as the hero row's step is).
    /// </summary>
    public double TavernRowZoom { get => _tavernRowZoom; private set => Set(ref _tavernRowZoom, value); }

    /// <summary>
    /// What each capsule and medal of the tavern row is scaled by inside the row, round the bottom of its slot: the
    /// overlay scale below 1, and 1 above it, where a mark already fills its card's step.
    /// </summary>
    public double TavernMarkZoom { get => _tavernMarkZoom; private set => Set(ref _tavernMarkZoom, value); }

    /// <summary>A frame round each minion of the tavern (frozen or not) whose purchase makes a triple or that a pinned strategy wants.</summary>
    public IReadOnlyList<ShopGlow> ShopGlows { get => _shopGlows; private set => Set(ref _shopGlows, value); }

    /// <summary>A tier medal over each option of the open Timewarped tavern; none while <see cref="TimewarpOfferState"/> says why.</summary>
    public IReadOnlyList<TimewarpMark> TimewarpMarks { get => _timewarpMarks; private set => Set(ref _timewarpMarks, value); }

    /// <summary>
    /// Why the open Timewarped tavern has no letters (loading, the pool not set up, offline...), in the words of the
    /// Timewarped panel (<see cref="TimewarpStateText"/>); empty while no such tavern is open or its letters are there.
    /// </summary>
    public string TimewarpOfferState { get => _timewarpOfferState; private set => Set(ref _timewarpOfferState, value); }

    /// <summary>The open choice is the Timewarped tavern's: its options lie on the tavern's own spots.</summary>
    private static bool TimewarpOffered(BattlegroundsView? view) =>
        view is { DiscoverOptions.Count: > 0 } && BgTimewarp.IsTavern(view.DiscoverSourceCardId);

    /// <summary>
    /// The left edge of a box <paramref name="width"/> wide centred on card <paramref name="slot"/> of
    /// <paramref name="count"/> in the tavern row, in the row's units.
    /// </summary>
    private static double ShopSlotLeft(int slot, int count, double width) =>
        ShopRowCenter + ((slot - ((count - 1) / 2.0)) * ShopMinionPitch) - (width / 2);

    /// <summary>The tavern row's scale and the triple frame's switch from the settings, on every snapshot.</summary>
    private void UpdateTavernRow(AppSettings settings)
    {
        var scale = SurfaceScale(settings);
        TavernRowWidth = ShopRowWidth / scale;
        TavernRowZoom = 1 / scale;
        TavernMarkZoom = Math.Min(1, scale);
        _tripleGlow = settings.ShowTripleGlow;
    }

    private void UpdateBgShop(BattlegroundsView view, bool highlight, string mode)
    {
        var timewarp = TimewarpOffered(view);
        var shopSize = view.Shop.Count;
        IReadOnlyList<ShopPick> advice = timewarp ? [] : view.ShopAdvice;
        // The race the advisor gave "Board synergy" for, by the advisor's own rule.
        var tribe = BattlegroundsAdvisor.BoardTribe(view.Board, _cards);
        // The minions of the strategies the player pinned (BgStrategiesPanel): a pin on the capsule and corner brackets.
        var pinned = timewarp ? new HashSet<int>() : BgStrategies.PinnedShopSlots(view.Shop, view.Strategies, _pinnedStrategies, _cards);
        // The minions pinned in the Library: the same pin and brackets, their own line in the tooltip.
        var minionPins = timewarp ? new HashSet<int>() : BgMinionPins.ShopSlots(view.Shop, _pinnedMinions, _cards);
        Replace(nameof(ShopBadges), advice, s => $"{mode}{shopSize}{tribe}{s.Slot}{s.Score}{s.Best}{s.Reason}{s.Placement:0.000}{pinned.Contains(s.Slot)}{minionPins.Contains(s.Slot)}", () => ShopBadges =
            [.. advice.Select(s => Capsule(s, shopSize, tribe, highlight, pinned.Contains(s.Slot), minionPins.Contains(s.Slot))).OfType<ShopBadge>()]);
        bool Bracketed(int slot) => pinned.Contains(slot) || minionPins.Contains(slot);
        IReadOnlyList<ShopPick> framed = [.. advice.Where(s => Bracketed(s.Slot) || (_tripleGlow && IsTriple(s)))];
        Replace(nameof(ShopGlows), framed, s => $"{shopSize}{s.Slot}{_tripleGlow && IsTriple(s)}{Bracketed(s.Slot)}", () => ShopGlows =
            [.. framed.Select(s => new ShopGlow(ShopSlotLeft(s.Slot, shopSize, TripleGlowWidth), _tripleGlow && IsTriple(s), Bracketed(s.Slot)))]);
        UpdateTimewarpMarks(view, timewarp, highlight, mode);
    }

    private static bool IsTriple(ShopPick pick) => pick.Reason.Split(" · ").Contains("Triple");

    /// <summary>
    /// The capsule of one minion: its copies as dots, the board's tribe for a synergy, the flexed arm for the best stats,
    /// the pin of a pinned strategy or minion, the buyers' place, the star of the best buy. Null when there is nothing to
    /// show, or in "Mark the best" when it is neither the best buy nor a strong one nor pinned.
    /// </summary>
    private static ShopBadge? Capsule(ShopPick pick, int shopSize, string? tribe, bool highlight, bool strategy, bool minionPin)
    {
        var pin = strategy || minionPin;
        var tags = pick.Reason.Split(" · ");
        var copies = tags.Contains("Triple") ? 2 : tags.Contains("Pair") ? 1 : 0;
        var synergy = tags.Contains("Board synergy") && BgIconSet.Tribe(tribe) is not null ? tribe! : string.Empty;
        var bestStats = highlight && tags.Contains("Best stats available");
        var best = highlight && pick.Best;
        var place = pick.Placement is { } p ? p.ToString("0.00", CultureInfo.CurrentCulture) : string.Empty;
        if (!pin && ((copies == 0 && synergy.Length == 0 && !bestStats && !best && place.Length == 0) || (highlight && !pick.Best && pick.Score < StrongPick)))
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

        if (strategy)
        {
            tip.Add(Loc.T("Overlay.BgPicks.StrategyTip"));
            words.Add(Loc.T("Overlay.Tag.Strategy"));
        }

        if (minionPin)
        {
            tip.Add(Loc.T("Overlay.BgPicks.PinnedMinionTip"));
            words.Add(Loc.T("Overlay.Tag.PinnedMinion"));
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
            Strategy = pin,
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
        TimewarpOfferState = open && numbers is { State: not OwnStatsState.Ok } ? TimewarpStateText(numbers.State) : string.Empty;
        var known = numbers is { State: OwnStatsState.Ok, Offer.Count: > 0 };
        IReadOnlyList<BgTimewarpCard> offer = !open || TimewarpOfferState.Length > 0 ? []
            : known ? [.. numbers!.Offer.Where(c => c.Slot >= 0)]
            : [.. view.DiscoverOptions.Select((o, i) => new BgTimewarpCard(o.CardId, o.Name, o.TechLevel, i, null, null, null, 0, false, false))];
        var count = view.DiscoverOptions.Count;
        var best = highlight ? view.DiscoverAdvice.Where(d => d.Best).Select(d => d.Slot).DefaultIfEmpty(-1).First() : -1;
        Replace(nameof(TimewarpMarks), offer, c => $"{mode}{count}{best}{known}{c.Slot}{c.Letter}{c.Placement:0.000}{c.Games}{c.HalfWidth:0.000}{c.Rankable}{c.AllTribes}", () => TimewarpMarks =
            [.. offer.Select(c => Mark(c, count, known, c.Slot == best))]);
    }

    private static TimewarpMark Mark(BgTimewarpCard card, int count, bool known, bool best)
    {
        var left = ShopSlotLeft(card.Slot, count, ShopMinionPitch);
        if (card is { Letter: { Length: > 0 } letter, Placement: { } mean })
        {
            var place = mean.ToString("0.00", CultureInfo.CurrentCulture);
            // "N games, ±h places" as the Timewarped panel says it: h is half the place's interval (in Duos in team places).
            var games = card.Games > 0 ? Loc.P("Overlay.Source.Games", card.Games) : string.Empty;
            var spread = games.Length > 0 && card.HalfWidth is { } h
                ? Loc.F("Overlay.Timewarp.Spread", games, h.ToString("0.00", CultureInfo.CurrentCulture))
                : games;
            var tip = new[]
            {
                Loc.F("Overlay.BgPicks.PlaceTipPlain", letter, place) + (spread.Length > 0 ? " · " + spread : string.Empty),
                card.AllTribes ? Loc.T("Overlay.Timewarp.AllBoardsTip") : string.Empty,
                card.Rankable ? string.Empty : Loc.T("Overlay.Timewarp.RoughTip"),
                Loc.T("Overlay.Source.Pool"),
            };
            return new TimewarpMark(left, letter, place, card.AllTribes, !card.Rankable, best) { Tip = string.Join('\n', tip.Where(l => l.Length > 0)) };
        }

        return known
            ? new TimewarpMark(left, string.Empty, Loc.T("Overlay.BgPicks.FewData"), false, false, best) { Tip = Loc.T("Overlay.BgPicks.TimewarpFew") }
            : new TimewarpMark(left, string.Empty, Loc.T("Overlay.Badge.NoData"), false, false, best) { Tip = Loc.T("Overlay.BgPicks.TimewarpNoData") };
    }
}
