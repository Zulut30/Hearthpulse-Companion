using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// Made-up Battlegrounds moments for the render scenes of the bar, the minion pool and the Timewarped cards
/// (<c>overlay-bgbar</c>, <c>overlay-bg-pool</c>, <c>overlay-bg-timewarp</c>, <c>-offline</c>), the same in both renderers.
/// The Timewarped cards are the card data's own (hsbg), with invented numbers; nothing is read from a game.
/// </summary>
public static class BgPoolScenes
{
    /// <summary>Turn 11 at tavern tier 5, between fights, with a confirmed lobby of five tribes.</summary>
    public static BattlegroundsView Bar() =>
        new(11, 5, 6, "TB_BaconShop_HERO_72", 24, 3, 3, false, false, false, [], ["BEAST", "DEMON", "ELEMENTAL", "MURLOC", "UNDEAD"], true,
            [], [], [], [], null, 0, [], []);

    /// <summary>
    /// The Timewarped tavern on an Elemental board: <paramref name="tier3"/> tier 3 and six tier 5 cards of the card data,
    /// graded S to D by invented places with their ±h (one too wide to rank by, one of every board's numbers, two with too
    /// few games) and three tier 3 cards in the open offer. Made-up ids stand in when the card data has none or too few.
    /// </summary>
    public static BgTimewarpView Timewarp(CardDb cards, OwnStatsState state, int tier3 = 12)
    {
        var known = cards.BgCards.Cards
            .Where(c => c.IsTimewarped && c.IsMinion && c.ParentId == 0 && c.TechLevel is 3 or 5)
            .Select(c => (Id: c.ExternalId, Name: cards.Get(c.ExternalId)?.Name ?? c.Name, Tier: c.TechLevel))
            .ToList();
        var threes = known.Where(c => c.Tier == 3).Take(tier3).ToList();
        var tier5 = known.Where(c => c.Tier == 5).Take(6).ToList();
        if (threes.Count == 0)
        {
            tier5 = [.. Enumerable.Range(1, 6).Select(i => ($"TW_SCENE_5_{i}", $"Timewarped Giant {i}", 5))];
        }

        threes.AddRange(Enumerable.Range(threes.Count + 1, Math.Max(0, tier3 - threes.Count)).Select(i => ($"TW_SCENE_3_{i}", $"Timewarped Minion {i}", 3)));

        var pool = new List<BgTimewarpCard>();
        foreach (var tier in new[] { threes, tier5 })
        {
            for (var i = 0; i < tier.Count; i++)
            {
                var (id, name, level) = tier[i];
                var few = i >= tier.Count - 2;
                var place = 3.35 + (i * Math.Min(0.18, 4.4 / tier.Count));
                pool.Add(new BgTimewarpCard(id, name, level, -1, few ? null : BgTimewarp.LetterOf(place, duos: false), few ? null : place, few ? null : 0.2 + (i * 0.01),
                    few ? 6 : Math.Max(40, 1400 - (i * 90)), Rankable: i != 3, AllTribes: i == 4)
                {
                    HalfWidth = few ? null : i == 3 ? 0.42 : 0.2 + (i * 0.005),
                });
            }
        }

        var offer = pool.Where(c => c.Tier == 3).Skip(1).Take(3).Select((c, slot) => c with { Slot = slot }).ToList();
        return new BgTimewarpView(new BgTableTribe("ELEMENTAL", 4, 6), offer, pool) { State = state };
    }

    /// <summary>
    /// The moments of the "Timewarped cards" tab's render frames (<c>overlay-timewarp-*</c>), by name: the tavern open, an
    /// Elemental board without an offer (also with "Few games" open), a long tier 3, an empty board, offline, and no tiers
    /// for the mode on a mixed board.
    /// </summary>
    public static IReadOnlyList<(string Name, BgTimewarpView View, bool OpenFew)> TimewarpTab(CardDb cards)
    {
        var board = Timewarp(cards, OwnStatsState.Ok) with { Offer = [] };
        return
        [
            ("offer", Timewarp(cards, OwnStatsState.Ok), false),
            ("board", board, false),
            ("few", board, true),
            ("long", Timewarp(cards, OwnStatsState.Ok, tier3: 44) with { Offer = [] }, false),
            ("empty", board with { Table = null }, false),
            ("offline", Timewarp(cards, OwnStatsState.Offline), false),
            ("nodata", Timewarp(cards, OwnStatsState.Unsupported, tier3: 44) with { Offer = [], Table = new BgTableTribe("BEAST", 2, 6) }, false),
        ];
    }

    /// <summary>A Battlegrounds game between fights (<see cref="Bar"/>) whose tavern has the given Timewarped cards.</summary>
    public static LiveSnapshot TimewarpMoment(BgTimewarpView timewarp) => LiveSnapshot.Empty with
    {
        Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_BATTLEGROUNDS", Battlegrounds = Bar() with { Timewarp = timewarp },
    };
}
