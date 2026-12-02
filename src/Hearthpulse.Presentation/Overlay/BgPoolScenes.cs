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
    /// The Timewarped tavern on an Elemental board: up to twelve tier 3 and six tier 5 cards of the card data, graded S to D
    /// by invented places (one too wide to rank by, one of every board's numbers, two with too few games) and three tier 3
    /// cards in the open offer. Made-up ids stand in when the card data has none.
    /// </summary>
    public static BgTimewarpView Timewarp(CardDb cards, OwnStatsState state)
    {
        var known = cards.BgCards.Cards
            .Where(c => c.IsTimewarped && c.IsMinion && c.ParentId == 0 && c.TechLevel is 3 or 5)
            .Select(c => (Id: c.ExternalId, Name: cards.Get(c.ExternalId)?.Name ?? c.Name, Tier: c.TechLevel))
            .ToList();
        var tier3 = known.Where(c => c.Tier == 3).Take(12).ToList();
        var tier5 = known.Where(c => c.Tier == 5).Take(6).ToList();
        if (tier3.Count == 0)
        {
            tier3 = [.. Enumerable.Range(1, 12).Select(i => ($"TW_SCENE_3_{i}", $"Timewarped Minion {i}", 3))];
            tier5 = [.. Enumerable.Range(1, 6).Select(i => ($"TW_SCENE_5_{i}", $"Timewarped Giant {i}", 5))];
        }

        var pool = new List<BgTimewarpCard>();
        foreach (var tier in new[] { tier3, tier5 })
        {
            for (var i = 0; i < tier.Count; i++)
            {
                var (id, name, level) = tier[i];
                var few = i >= tier.Count - 2;
                var place = 3.35 + (i * 0.18);
                pool.Add(new BgTimewarpCard(id, name, level, -1, few ? null : BgTimewarp.LetterOf(place, duos: false), few ? null : place, few ? null : 0.2 + (i * 0.01),
                    few ? 6 : 1400 - (i * 90), Rankable: i != 3, AllTribes: i == 4));
            }
        }

        var offer = pool.Where(c => c.Tier == 3).Skip(1).Take(3).Select((c, slot) => c with { Slot = slot }).ToList();
        return new BgTimewarpView(new BgTableTribe("ELEMENTAL", 4, 6), offer, pool) { State = state };
    }
}
