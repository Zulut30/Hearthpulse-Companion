using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Core.Battlegrounds;

/// <summary>Why a strategy cannot be built in this game.</summary>
public enum BgStrategyBlock
{
    /// <summary>It can be built.</summary>
    None,

    /// <summary>Its tribe is out of the lobby: its core minions never appear in the tavern.</summary>
    Tribes,

    /// <summary>A core card is not in this patch's pool (rotated out, or Duos-only in a solo game).</summary>
    Pool,
}

/// <summary>
/// One Battlegrounds strategy (a comp of the site's service or the stats pool, docs/bg-meta-sources.md section 4) as the
/// overlay's strategy tier list shows it: the tier letter, the main tribe, the core cards and the numbers the data has.
/// </summary>
/// <param name="Name">The source's title with the cards it names in the card data's language (<see cref="BgStrategyNames.Localize"/>).</param>
/// <param name="Tier">S to D; empty when the source gives none.</param>
/// <param name="Difficulty">The source's word ("easy", "medium", "hard"); empty without one.</param>
/// <param name="Tribes">Race keys; the first is the main tribe. Empty when the comp has no clear tribe.</param>
/// <param name="CoreCardIds">The core cards this game's pool has, lowest tavern tier first.</param>
/// <param name="AddonCardIds">The supporting cards this game's pool has, lowest tavern tier first.</param>
/// <param name="Placement">The comp's average place at the player's MMR; null when the source publishes none.</param>
/// <param name="Blocked">Why it cannot be built in this lobby; <see cref="BgStrategyBlock.None"/> when it can.</param>
public sealed record BgStrategy(
    string Id,
    string Name,
    string Tier,
    string Difficulty,
    IReadOnlyList<string> Tribes,
    IReadOnlyList<string> CoreCardIds,
    IReadOnlyList<string> AddonCardIds,
    double? Placement,
    string? WhenToCommit,
    string? Tip,
    BgStrategyBlock Blocked);

/// <summary>
/// The strategy tier list of one game and the tavern minions of the strategies the player pinned. Pure functions over the
/// meta's comps, the lobby's tribes and the card data; the player sees all of it (the lobby's tribes are on screen).
/// </summary>
public static class BgStrategies
{
    /// <summary>The tier letters in the list's order.</summary>
    public static readonly IReadOnlyList<string> TierOrder = ["S", "A", "B", "C", "D"];

    /// <summary>
    /// Every comp the advisor may use in this game, buildable or not, best tier first. Comps without cards are left out
    /// when others have cards, as the advisor leaves them out. The lobby counts once four tribes are known; before that
    /// no comp is blocked for its tribe.
    /// </summary>
    public static IReadOnlyList<BgStrategy> Build(IEnumerable<MetaComp> comps, IReadOnlyCollection<string> lobbyRaces, bool duos, CardDb cards, int bracket)
    {
        var list = comps.ToList();
        var withCards = list.Exists(c => c.Cards.Count > 0);
        var lobbyKnown = lobbyRaces.Count >= 4;
        return list
            .Where(c => !withCards || c.Cards.Count > 0)
            .Select(c => Strategy(c, lobbyRaces, lobbyKnown, duos, cards, bracket))
            .OrderBy(s => TierRank(s.Tier))
            .ThenBy(s => s.Placement ?? double.MaxValue)
            .ThenBy(s => s.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>The 0-based tavern slots whose minion belongs to one of the pinned strategies (core or supporting card).</summary>
    public static IReadOnlySet<int> PinnedShopSlots(IReadOnlyList<BgMinion> shop, IReadOnlyList<BgStrategy> strategies, IReadOnlyCollection<string> pinnedIds, CardDb cards)
    {
        var wanted = strategies
            .Where(s => pinnedIds.Contains(s.Id))
            .SelectMany(s => s.CoreCardIds.Concat(s.AddonCardIds))
            .ToHashSet(StringComparer.Ordinal);
        var slots = new HashSet<int>();
        if (wanted.Count == 0)
        {
            return slots;
        }

        for (var i = 0; i < shop.Count; i++)
        {
            if (wanted.Contains(BattlegroundsAdvisor.NormalId(shop[i].CardId, cards)))
            {
                slots.Add(i);
            }
        }

        return slots;
    }

    /// <summary>
    /// The pinned ids after the player pressed the pin of <paramref name="id"/>: a pinned one is unpinned; a new one is
    /// pinned last, and past <paramref name="max"/> the oldest pin goes.
    /// </summary>
    public static List<string> TogglePin(IReadOnlyList<string> pinned, string id, int max)
    {
        if (pinned.Contains(id, StringComparer.Ordinal))
        {
            return [.. pinned.Where(p => p != id)];
        }

        var next = pinned.Append(id).ToList();
        return next.Count > max ? next[(next.Count - max)..] : next;
    }

    private static BgStrategy Strategy(MetaComp comp, IReadOnlyCollection<string> lobbyRaces, bool lobbyKnown, bool duos, CardDb cards, int bracket)
    {
        var tribes = comp.Tribes.Count == 0 && BattlegroundsMeta.TribeForComp(comp.Id) is { } prefix ? [prefix] : comp.Tribes;
        var placement = comp.External ? (double?)null
            : comp.PlacementAtMmr.TryGetValue(bracket, out var p) ? p
            : comp.AveragePlacement > 0 ? comp.AveragePlacement : null;
        var tier = TierOrder.Contains(comp.PowerLevel) ? comp.PowerLevel
            : placement is { } place ? BattlegroundsAdvisor.TierOf(place) : string.Empty;
        // An external comp names no tribes: its lobby is decided by whether its core cards can appear there.
        var tribesOut = lobbyKnown && (comp.External ? !BattlegroundsMeta.CoreInLobby(comp, cards, lobbyRaces) : !tribes.All(lobbyRaces.Contains));
        var poolOut = comp.Cards.Any(c => c.Status == "CORE" && !Available(c.CardId, cards, duos))
            || (comp.Cards.Count > 0 && !comp.Cards.Any(c => Available(c.CardId, cards, duos)));
        return new BgStrategy(
            comp.Id,
            BgStrategyNames.Localize(comp.Name, comp.Cards.Select(c => c.CardId), cards),
            tier,
            comp.Difficulty,
            tribes,
            InPool(comp, cards, duos, core: true),
            InPool(comp, cards, duos, core: false),
            placement,
            comp.WhenToCommit,
            comp.Tip,
            tribesOut ? BgStrategyBlock.Tribes : poolOut ? BgStrategyBlock.Pool : BgStrategyBlock.None);
    }

    private static List<string> InPool(MetaComp comp, CardDb cards, bool duos, bool core) =>
        comp.Cards
            .Where(c => (c.Status == "CORE") == core && Available(c.CardId, cards, duos))
            .Select(c => c.CardId)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => cards.Get(id)?.TechLevel ?? 0)
            .ToList();

    private static bool Available(string cardId, CardDb cards, bool duos) =>
        cards.InBattlegroundsPool(cardId) && (duos || cards.Get(cardId)?.IsBattlegroundsDuosExclusive != true);

    private static int TierRank(string tier) => tier switch { "S" => 0, "A" => 1, "B" => 2, "C" => 3, "D" => 4, _ => 5 };
}
