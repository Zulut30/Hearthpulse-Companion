using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Core.Battlegrounds;

/// <summary>
/// The minions the player pinned in the Library of the Battlegrounds hub (<see cref="AppSettings.PinnedBgMinions"/>):
/// which tavern slots offer one of them, from the tavern the player sees.
/// </summary>
public static class BgMinionPins
{
    /// <summary>The 0-based tavern slots whose minion (or its golden copy) is pinned.</summary>
    public static IReadOnlySet<int> ShopSlots(IReadOnlyList<BgMinion> shop, IReadOnlyCollection<string> pinnedIds, CardDb cards)
    {
        var slots = new HashSet<int>();
        if (pinnedIds.Count == 0)
        {
            return slots;
        }

        for (var i = 0; i < shop.Count; i++)
        {
            if (pinnedIds.Contains(BattlegroundsAdvisor.NormalId(shop[i].CardId, cards)))
            {
                slots.Add(i);
            }
        }

        return slots;
    }

    /// <summary>
    /// The highest tavern tier the Library offers: 6, or 7 when this lobby reaches it or the pool has minions of it (a
    /// trinket or an anomaly can open tier 7 in the middle of a game, so its minions stay browsable).
    /// </summary>
    public static int LibraryTiers(int lobbyMaxTier, IEnumerable<Card> poolMinions) =>
        Math.Clamp(Math.Max(lobbyMaxTier, poolMinions.Select(c => c.TechLevel).DefaultIfEmpty(0).Max()), 6, 7);
}
