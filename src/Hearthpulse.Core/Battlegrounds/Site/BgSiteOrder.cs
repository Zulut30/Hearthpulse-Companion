namespace Hearthpulse.Core.Battlegrounds.Site;

/// <summary>
/// The order hearthpulse.net gives the entries of a Battlegrounds tier list (read from the site's pages and code on
/// 2026-12-04, docs/bg-site-stats.md section 6): tier by tier in the list's tier order, and inside a tier by the
/// list's own rule. Minions and comps keep the service's order, as the site does; heroes and trinkets do not.
/// </summary>
public static class BgSiteOrder
{
    /// <summary>
    /// Heroes (/heroes/, Solo and Duos): average place low to high at the two decimals the site shows, then dbfId low
    /// to high; a hero without a place goes last in its tier.
    /// </summary>
    public static IReadOnlyList<BgSiteTierEntry> Heroes(BgSiteTierList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return ByTier(list, tier => tier
            .OrderBy(e => e.AveragePlacement is null)
            .ThenBy(e => Shown(e.AveragePlacement))
            .ThenBy(e => e.DbfId));
    }

    /// <summary>
    /// Trinkets (/battlegrounds/tier-list/?list=trinkets): average place low to high, then pick rate high to low, then
    /// name; an entry without a place goes last, one without a pick rate after those with one.
    /// </summary>
    /// <param name="name">The name the entry is shown under (the site compares its own Russian names).</param>
    public static IReadOnlyList<BgSiteTierEntry> Trinkets(BgSiteTierList list, Func<BgSiteTierEntry, string> name, StringComparer nameOrder)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(name);
        return ByTier(list, tier => tier
            .OrderBy(e => e.AveragePlacement is null)
            .ThenBy(e => e.AveragePlacement ?? 0)
            .ThenByDescending(e => e.PickRate ?? -1)
            .ThenBy(name, nameOrder));
    }

    /// <summary>
    /// The list's tiers in the service's order (a letter only the entries carry comes after the named ones), each
    /// ordered by <paramref name="order"/>; LINQ's sorts are stable, so full ties keep the service's order.
    /// </summary>
    private static List<BgSiteTierEntry> ByTier(BgSiteTierList list, Func<IEnumerable<BgSiteTierEntry>, IEnumerable<BgSiteTierEntry>> order) =>
        list.AvailableTiers.Concat(list.Entries.Select(e => e.Tier)).Distinct(StringComparer.Ordinal)
            .SelectMany(tier => order(list.Entries.Where(e => string.Equals(e.Tier, tier, StringComparison.Ordinal))))
            .ToList();

    /// <summary>The place as the site compares it: the number it shows, two decimals.</summary>
    private static double Shown(double? place) => Math.Round(place ?? 0, 2, MidpointRounding.AwayFromZero);
}
