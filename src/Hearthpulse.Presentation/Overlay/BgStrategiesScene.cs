using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The strategy tier list and the tavern marks for render checks (<c>--render-ui</c>, group <c>bgstrategies</c>, both
/// renderers): comps shaped like the site's list in a lobby of demons, beasts, murlocs, quilboar and elementals, so the
/// undead, mech, pirate, dragon and aberration comps drop out; and a tavern with the elemental strategy's minions next to
/// a triple. The core cards are taken from the loaded card data's tavern pool by tribe: fixed ids of one patch are out
/// of the pool after the next, and every comp then hides as unbuildable. The elemental strategy also has a description,
/// a moment to commit and two supporting cards, for the frame that opens it.
/// </summary>
public static class BgStrategiesScene
{
    /// <summary>The elemental strategy the tavern scene pins.</summary>
    public const string Elementals = "hsreplay-95";

    /// <summary>An undead strategy this lobby cannot build: pinned, it stays on top with the reason.</summary>
    public const string Undead = "hsreplay-3";

    private static readonly string[] Lobby = ["DEMON", "BEAST", "MURLOC", "QUILBOAR", "ELEMENTAL"];

    private const string ElementalsTip = "Усиливайте элементалей таверны и разыгрывайте их, пока они растут, — к 7-му ходу стол сильнее, чем у соперников.";

    private const string ElementalsWhen = "к 6-му ходу, если в таверне два элементаля 4-го уровня";

    /// <summary>The comps; <c>Skip</c> starts a second comp of a tribe further down its pool, so the two differ.</summary>
    private static readonly (string Id, string Name, string Tier, string Difficulty, string Tribe, int Skip)[] Comps =
    [
        ("hsreplay-3", "Нежить - APM-нежить", "S", "easy", "UNDEAD", 0),
        ("hsreplay-95", "Элементали - Живой азерит", "S", "medium", "ELEMENTAL", 0),
        ("hsreplay-76", "Свинобразы - APM-усиление таверны", "S", "easy", "QUILBOAR", 0),
        ("hsreplay-31", "Мурлоки - Ключевые слова", "S", "medium", "MURLOC", 0),
        ("hsreplay-87", "Звери - Вкуснющий омар", "S", "hard", "BEAST", 0),
        ("hsreplay-99", "Механизмы - APM-магнетизм", "A", "easy", "MECHANICAL", 0),
        ("hsreplay-13", "Демоны - Урон себе", "A", "easy", "DEMON", 0),
        ("hsreplay-92", "Элементали - Вольная буря", "A", "easy", "ELEMENTAL", 2),
        ("hsreplay-89", "Пираты - APM-золотые", "A", "easy", "PIRATE", 0),
        ("hsreplay-56", "Мурлоки - Magicfin", "A", "easy", "MURLOC", 2),
        ("hsreplay-101", "Драконы - Copebringer", "B", "hard", "DRAGON", 0),
        ("hsreplay-12", "Звери - Призыв", "B", "medium", "BEAST", 2),
        ("hsreplay-97", "Аберрации - Sludge", "B", "medium", "ABERRATION", 0),
    ];

    /// <summary>The meta's comps as <c>BattlegroundsMeta.WithExternal</c> makes them: external, a tier letter, no place.</summary>
    public static IReadOnlyList<MetaComp> MetaComps(CardDb cards) =>
    [
        .. Comps.Select(c => new MetaComp(c.Id, c.Name, c.Tier, c.Difficulty, [c.Tribe],
            [
                .. Core(cards, c.Tribe, c.Skip).Select(id => new MetaCompCard(id, "CORE")),
                .. Core(cards, c.Tribe, 4).Take(c.Id == Elementals ? 2 : 0).Select(id => new MetaCompCard(id, "ADDON")),
            ],
            c.Id == Elementals ? ElementalsWhen : null, c.Id == Elementals ? ElementalsTip : null, 0, new Dictionary<int, double>(), new Dictionary<string, (int, double)>(StringComparer.Ordinal))
        {
            External = true,
        }),
    ];

    /// <summary>The strategy list in another made-up lobby, as the advisor builds it at the top 50 % (the hub's scenes).</summary>
    public static IReadOnlyList<BgStrategy> For(IReadOnlyList<string> lobby, CardDb cards) => BgStrategies.Build(MetaComps(cards), lobby, false, cards, 50);

    /// <summary>
    /// The same turn without strategies: in Solo before the meta has loaded (no source line), or in Duos with the meta
    /// loaded (the site's comps are solo numbers).
    /// </summary>
    public static BattlegroundsView Empty(CardDb cards, bool duos) =>
        Game(cards) with { IsDuos = duos, MetaSource = duos ? "Hearthpulse" : null, Strategies = [], ShopAdvice = [] };

    /// <summary>
    /// A recruit turn of this lobby with its strategy list: three of the elemental strategy's minions on the board, and a
    /// tavern of seven: a triple outside the strategy (0), a strategy minion with a synergy (1), a plain minion (2), a
    /// triple of the strategy (3: frame and brackets), another plain one (4), a pair (5) and the strategy's first core
    /// minion alone (6).
    /// </summary>
    public static BattlegroundsView Game(CardDb cards)
    {
        var strategy = Core(cards, "ELEMENTAL", 0);
        var other = Core(cards, "BEAST", 0);
        string[] tavern = strategy.Count >= 3 && other.Count >= 4
            ? [other[0], strategy[1], other[1], strategy[2], other[2], other[3], strategy[0]]
            : [];
        return new BattlegroundsView(8, 4, 6, "TB_BaconShop_HERO_37", 30, 0, 1, false, false, false, [], Lobby, true, [], [], [],
            [.. strategy.Take(3).Select(id => new BgMinion(id, id, 2, 3, false, 1, []))], null, 0,
            [.. tavern.Select(id => new BgMinion(id, id, 3, 3, false, 3, []))], [])
        {
            Strategies = For(Lobby, cards),
            ShopAdvice = tavern.Length == 0 ? [] :
            [
                Pick(tavern, 0, "Triple", 70),
                Pick(tavern, 1, "Board synergy", 60, placement: 4.05),
                Pick(tavern, 2, string.Empty, 30),
                Pick(tavern, 3, "Triple · Board synergy", 80, best: true),
                Pick(tavern, 4, string.Empty, 25),
                Pick(tavern, 5, "Pair", 40),
                Pick(tavern, 6, string.Empty, 20),
            ],
        };
    }

    /// <summary>
    /// Up to four tavern minions of <paramref name="tribe"/> alone (a second tribe would let another lobby build it),
    /// highest tier first, from the <paramref name="skip"/>-th on. Empty without card data.
    /// </summary>
    private static List<string> Core(CardDb cards, string tribe, int skip) =>
        [
            .. cards.BattlegroundsMinions
                .Where(c => c.Races.Count == 1 && c.Races[0] == tribe && !c.IsBattlegroundsDuosExclusive && c.TechLevel >= 3)
                .OrderByDescending(c => c.TechLevel)
                .ThenBy(c => c.Id, StringComparer.Ordinal)
                .Skip(skip)
                .Take(4)
                .Select(c => c.Id),
        ];

    private static ShopPick Pick(string[] tavern, int slot, string reason, int score, bool best = false, double? placement = null) =>
        new(tavern[slot], tavern[slot], 3, score, reason, best, slot) { Placement = placement };
}
