using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The tavern row for render checks (<c>--render-ui</c>, group <c>bgshop</c>, both renderers): made-up recruit turns
/// with every capsule mark, the triple rings, and the Timewarped tavern open with every kind of medal or without its
/// numbers. Three elementals on the board, so a synergy names the tribe.
/// </summary>
public static class BgShopScene
{
    private static readonly string[] Lobby = ["DEMON", "BEAST", "MURLOC", "QUILBOAR", "ELEMENTAL"];

    private static readonly string[] Board = ["BG31_815", "BG31_816", "BG31_818"];

    /// <summary>The Timewarped tavern's offer of the owner's log (2026-12-02 11:15:48) and one more card.</summary>
    private static readonly string[] Offer = ["BG37_Giant_805", "BG37_Giant_911", "BG34_Treasure_610", "BG34_Giant_202", "BG34_Giant_001"];

    /// <summary>
    /// Six minions: a triple with the best stats (the best buy), a pair with a synergy and the buyers' place, a synergy,
    /// one with nothing to say, the best stats with a place, and a pair.
    /// </summary>
    public static BattlegroundsView Marks() => Recruit(6,
        Pick(0, "Triple · Best stats available", 90, best: true),
        Pick(1, "Pair · Board synergy", 60, placement: 4.12),
        Pick(2, "Board synergy", 55),
        Pick(3, "Core · Fits tribe", 20),
        Pick(4, "Best stats available", 45, placement: 3.55),
        Pick(5, "Pair", 42));

    /// <summary>Seven minions, two of which make a triple (one of them frozen in the game; the rings do not tell).</summary>
    public static BattlegroundsView Triples() => Recruit(7,
        Pick(1, "Triple", 80, best: true),
        Pick(3, "Pair · Board synergy", 50, placement: 4.4),
        Pick(6, "Triple · Board synergy", 70));

    /// <summary>
    /// The Timewarped tavern open on five options in the given state of the pool's numbers: with them, a letter of the
    /// board's tribe, one of every board, a rough one, one below the thresholds and one more letter.
    /// </summary>
    public static BattlegroundsView Timewarp(OwnStatsState state)
    {
        BgTimewarpCard Card(int slot, string? letter, double? place, bool rankable = true, bool allTribes = false) =>
            new(Offer[slot], Offer[slot], 3, slot, letter, place, place is null ? null : 0.3, place is null ? 0 : 140 + (slot * 20), rankable, allTribes);

        return Recruit(5, Pick(0, "Triple", 80)) with
        {
            DiscoverOptions = [.. Offer.Select(id => new BgDiscoverOption(id, id, 3, null))],
            DiscoverAdvice = [.. Offer.Select((id, i) => new ShopPick(id, id, 3, 50 - i, string.Empty, i == 0, i))],
            DiscoverSource = "BG34_BlackMarket",
            DiscoverSourceCardId = BgTimewarp.TavernSource,
            Timewarp = new BgTimewarpView(new BgTableTribe("ELEMENTAL", 3, 3),
                state == OwnStatsState.Ok ? [Card(0, "S", 3.21), Card(1, "B", 4.42, allTribes: true), Card(2, "A", 3.88, rankable: false), Card(3, null, null), Card(4, "C", 4.71)] : [],
                [])
            {
                State = state,
            },
        };
    }

    private static ShopPick Pick(int slot, string reason, int score, bool best = false, double? placement = null) =>
        new($"BG_SHOP_{slot}", $"Minion {slot}", 2, score, reason, best, slot) { Placement = placement };

    private static BattlegroundsView Recruit(int shop, params ShopPick[] advice) =>
        new(8, 4, 6, "TB_BaconShop_HERO_37", 30, 0, 1, false, false, false, [], Lobby, true, [], [], [],
            [.. Board.Select(id => new BgMinion(id, id, 2, 3, false, 1, []))], null, 0,
            [.. Enumerable.Range(0, shop).Select(i => new BgMinion($"BG_SHOP_{i}", $"Minion {i}", 2, 2, false, 2, []))], [])
        {
            ShopAdvice = advice,
        };
}
