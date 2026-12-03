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
/// renderers): comps of the site's list (ids and core cards of its 2026-12-03 answer) in a lobby of demons, beasts,
/// murlocs, quilboar and elementals, so the undead, mech, pirate, dragon and aberration comps drop out; and a tavern with
/// the elemental strategy's minions next to a triple.
/// </summary>
public static class BgStrategiesScene
{
    /// <summary>The elemental strategy the tavern scene pins.</summary>
    public const string Elementals = "hsreplay-95";

    /// <summary>An undead strategy this lobby cannot build: pinned, it stays on top with the reason.</summary>
    public const string Undead = "hsreplay-3";

    private static readonly string[] Lobby = ["DEMON", "BEAST", "MURLOC", "QUILBOAR", "ELEMENTAL"];

    private static readonly (string Id, string Name, string Tier, string Difficulty, string Tribe, string[] Core)[] Comps =
    [
        ("hsreplay-3", "Нежить - APM-нежить", "S", "easy", "UNDEAD", ["BG25_010", "BG36_515", "BG34_692", "BG33_825", "BG33_823"]),
        ("hsreplay-95", "Элементали - Живой азерит", "S", "medium", "ELEMENTAL", ["BG35_881", "BG35_883", "BG_LOE_077", "BG28_707", "BG36_701"]),
        ("hsreplay-76", "Свинобразы - APM-усиление таверны", "S", "easy", "QUILBOAR", ["BG28_633", "BG35_883", "BG_LOE_077"]),
        ("hsreplay-31", "Мурлоки - Ключевые слова", "S", "medium", "MURLOC", ["BG36_700", "BG33_318", "BG_LOE_077", "BG31_148", "BG36_701"]),
        ("hsreplay-87", "Звери - Вкуснющий омар", "S", "hard", "BEAST", ["BG36_208", "BG25_354", "BG36_202", "BG36_204"]),
        ("hsreplay-99", "Механизмы - APM-магнетизм", "A", "easy", "MECHANICAL", ["BG36_367", "BG33_825", "BG33_823", "BG36_851", "BG26_149"]),
        ("hsreplay-13", "Демоны - Урон себе", "A", "easy", "DEMON", ["BG_LOE_077", "BG36_762", "BG35_883", "BG32_873", "BG36_733"]),
        ("hsreplay-92", "Элементали - Вольная буря", "A", "easy", "ELEMENTAL", ["BG34_858", "BG36_352", "BGS_123", "BG_LOE_077", "BG36_701"]),
        ("hsreplay-89", "Пираты - APM-золотые", "A", "easy", "PIRATE", ["BG33_823", "BG36_344", "BG36_523"]),
        ("hsreplay-56", "Мурлоки - Magicfin", "A", "easy", "MURLOC", ["BG26_ICC_901", "BG22_403", "BG_LOE_077", "BG33_890t", "BG33_891", "BG32_821"]),
        ("hsreplay-101", "Драконы - Copebringer", "B", "hard", "DRAGON", ["BG36_849", "BG36_364", "BGS_040", "BG29_813"]),
        ("hsreplay-12", "Звери - Призыв", "B", "medium", "BEAST", ["BGS_018", "BG25_354", "BG36_204", "BG36_208", "BG26_802", "BG35_604"]),
        ("hsreplay-97", "Аберрации - Sludge", "B", "medium", "ABERRATION", ["BG26_ICC_901", "BG32_821", "BG36_115", "BG36_320", "BG36_104"]),
    ];

    /// <summary>The meta's comps as <c>BattlegroundsMeta.WithExternal</c> makes them: external, a tier letter, no place.</summary>
    public static IReadOnlyList<MetaComp> MetaComps() =>
    [
        .. Comps.Select(c => new MetaComp(c.Id, c.Name, c.Tier, c.Difficulty, [c.Tribe], [.. c.Core.Select(id => new MetaCompCard(id, "CORE"))],
            null, null, 0, new Dictionary<int, double>(), new Dictionary<string, (int, double)>(StringComparer.Ordinal))
        {
            External = true,
        }),
    ];

    /// <summary>A recruit turn of this lobby with its strategy list; seven minions in the tavern (<see cref="Tavern"/>).</summary>
    public static BattlegroundsView Game(CardDb cards) =>
        new BattlegroundsView(8, 4, 6, "TB_BaconShop_HERO_37", 30, 0, 1, false, false, false, [], Lobby, true, [], [], [],
            [.. Board.Select(id => new BgMinion(id, id, 2, 3, false, 1, []))], null, 0,
            [.. Tavern.Select(id => new BgMinion(id, id, 3, 3, false, 3, []))], [])
        {
            Strategies = BgStrategies.Build(MetaComps(), Lobby, false, cards, 50),
            ShopAdvice =
            [
                Pick(0, "Triple", 70),
                Pick(1, "Board synergy", 60, placement: 4.05),
                Pick(2, string.Empty, 30),
                Pick(3, "Triple · Board synergy", 80, best: true),
                Pick(4, string.Empty, 25),
                Pick(5, "Pair", 40),
                Pick(6, string.Empty, 20),
            ],
        };

    /// <summary>Three elementals on the board, so a synergy names the tribe.</summary>
    private static readonly string[] Board = ["BG35_881", "BG28_707", "BG36_701"];

    /// <summary>
    /// The tavern: a triple outside the strategy (0), a strategy minion with a synergy (1), a plain minion (2), a triple of
    /// the strategy (3: frame and brackets), another plain one (4), a pair (5) and the strategy's core minion alone (6).
    /// </summary>
    private static readonly string[] Tavern = ["BG36_204", "BG35_883", "BG36_208", "BG28_707", "BG25_354", "BG36_202", "BG_LOE_077"];

    private static ShopPick Pick(int slot, string reason, int score, bool best = false, double? placement = null) =>
        new(Tavern[slot], Tavern[slot], 3, score, reason, best, slot) { Placement = placement };
}
