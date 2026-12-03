using System.Text;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// The strategy tier list of the overlay (<see cref="BgStrategies"/>): which comps a lobby can build, their tier order,
/// the pin rule and the tavern slots a pinned strategy marks.
/// </summary>
public sealed class BgStrategiesTests
{
    private static readonly string[] Lobby = ["DEMON", "BEAST", "MURLOC", "QUILBOAR", "ELEMENTAL"];

    [Fact]
    public void A_lobby_leaves_out_the_comps_whose_tribe_or_core_it_cannot_offer()
    {
        var list = BgStrategies.Build(Comps(), Lobby, duos: false, Cards(), 50);

        Assert.Equal(BgStrategyBlock.None, Block(list, "elementals"));
        Assert.Equal(BgStrategyBlock.None, Block(list, "beasts"));
        // External: its core has Undead and Pirates, none of them in the lobby.
        Assert.Equal(BgStrategyBlock.Tribes, Block(list, "undead"));
        // A pool comp names its tribes: Mechs are out.
        Assert.Equal(BgStrategyBlock.Tribes, Block(list, "mechs"));
        // A core card rotated out of the pool.
        Assert.Equal(BgStrategyBlock.Pool, Block(list, "rotated"));
        // A Duos-only core card blocks a solo game, not a Duos one.
        Assert.Equal(BgStrategyBlock.Pool, Block(list, "duos"));
        Assert.Equal(BgStrategyBlock.None, Block(BgStrategies.Build(Comps(), Lobby, duos: true, Cards(), 50), "duos"));
    }

    [Fact]
    public void Before_the_lobby_is_known_no_comp_is_blocked_for_its_tribe()
    {
        var list = BgStrategies.Build(Comps(), ["DEMON", "BEAST"], duos: false, Cards(), 50);

        Assert.Equal(BgStrategyBlock.None, Block(list, "undead"));
        Assert.Equal(BgStrategyBlock.None, Block(list, "mechs"));
        Assert.Equal(BgStrategyBlock.Pool, Block(list, "rotated"));
    }

    [Fact]
    public void Strategies_come_by_tier_then_place_and_carry_the_cards_the_pool_has()
    {
        var list = BgStrategies.Build(Comps(), Lobby, duos: false, Cards(), 20);

        // S before A before B; the pool comp's letter comes from its place at the bracket (3.6 at top 20% -> S), then
        // the place orders it before the external S, which has none; the name orders comps without one; a comp without a
        // letter goes last.
        Assert.Equal(["beasts", "elementals", "duos", "undead", "mechs", "rotated", "murloc_plain"], list.Select(s => s.Id));
        var beasts = list[0];
        Assert.Equal(("S", 3.6), (beasts.Tier, beasts.Placement));
        Assert.Equal(["BEAST"], beasts.Tribes);
        // Lowest tier first; the rotated-out supporting card is dropped.
        Assert.Equal(["BG_BEAST_2", "BG_BEAST_1"], beasts.CoreCardIds);
        Assert.Equal(["BG_ANY"], beasts.AddonCardIds);
        // External comps publish no place; a pool comp's id names its tribe when its tribe list is empty.
        Assert.Null(list.Single(s => s.Id == "elementals").Placement);
        Assert.Equal(["MURLOC"], list.Single(s => s.Id == "murloc_plain").Tribes);
    }

    [Fact]
    public void Comps_without_cards_are_left_out_when_others_have_cards()
    {
        var empty = Comp("empty", "S", external: true, []);

        Assert.DoesNotContain(BgStrategies.Build([.. Comps(), empty], Lobby, false, Cards(), 50), s => s.Id == "empty");
        Assert.Single(BgStrategies.Build([empty], Lobby, false, Cards(), 50));
    }

    [Fact]
    public void A_pin_toggles_and_a_third_one_replaces_the_oldest()
    {
        List<string> pins = [];
        pins = BgStrategies.TogglePin(pins, "a", 2);
        pins = BgStrategies.TogglePin(pins, "b", 2);
        Assert.Equal(["a", "b"], pins);

        Assert.Equal(["b", "c"], BgStrategies.TogglePin(pins, "c", 2));
        Assert.Equal(["b"], BgStrategies.TogglePin(pins, "a", 2));
    }

    [Fact]
    public void The_tavern_marks_the_minions_of_pinned_strategies_only_golden_ones_too()
    {
        var cards = Cards();
        var list = BgStrategies.Build(Comps(), Lobby, false, cards, 50);
        IReadOnlyList<BgMinion> shop =
        [
            Minion("BG_ELEM_1"), Minion("BG_BEAST_1"), Minion("BG_ELEM_2_G"), Minion("BG_ANY"), Minion("BG_OTHER"),
        ];

        // Elementals pinned: its two core minions, the golden copy by its normal card.
        Assert.Equal([0, 2], BgStrategies.PinnedShopSlots(shop, list, ["elementals"], cards).Order());
        // Two pins: Beasts' core and its supporting card join.
        Assert.Equal([0, 1, 2, 3], BgStrategies.PinnedShopSlots(shop, list, ["elementals", "beasts"], cards).Order());
        Assert.Empty(BgStrategies.PinnedShopSlots(shop, list, [], cards));
        // A pinned id the meta no longer has marks nothing.
        Assert.Empty(BgStrategies.PinnedShopSlots(shop, list, ["gone"], cards));
    }

    [Fact]
    public void The_advisor_puts_the_list_into_the_view_with_the_lobby_rule()
    {
        var meta = new BattlegroundsMeta(
            new Dictionary<int, IReadOnlyDictionary<string, MetaHero>> { [100] = new Dictionary<string, MetaHero>() },
            [],
            Comps(),
            new Dictionary<string, MetaTrinket>(),
            new Dictionary<int, IReadOnlyDictionary<string, MetaCard>>(),
            new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc));
        var view = new BattlegroundsAdvisor { Meta = meta }.Enrich(View(Lobby), 7000, Cards());

        Assert.Equal(BgStrategyBlock.Tribes, view.Strategies.Single(s => s.Id == "undead").Blocked);
        Assert.Contains(view.Strategies, s => s.Id == "elementals" && s.Blocked == BgStrategyBlock.None);
    }

    private static BgStrategyBlock Block(IReadOnlyList<BgStrategy> list, string id) => list.Single(s => s.Id == id).Blocked;

    private static BgMinion Minion(string id) => new(id, id, 2, 2, false, 2, []);

    private static List<MetaComp> Comps() =>
    [
        Comp("elementals", "S", external: true, [("BG_ELEM_1", "CORE"), ("BG_ELEM_2", "CORE")]),
        Comp("undead", "A", external: true, [("BG_UNDEAD_1", "CORE"), ("BG_PIRATE_1", "CORE")]),
        Comp("mechs", "B", external: false, [("BG_MECH_1", "CORE")], ["MECHANICAL"], placement: 4.4),
        Comp("rotated", "B", external: true, [("BG_ELEM_1", "CORE"), ("BG_GONE", "CORE")]),
        Comp("duos", "A", external: true, [("BG_DUOS", "CORE"), ("BG_BEAST_1", "CORE")]),
        Comp("beasts", string.Empty, external: false, [("BG_BEAST_2", "CORE"), ("BG_BEAST_1", "CORE"), ("BG_ANY", "ADDON"), ("BG_GONE", "ADDON")], ["BEAST"], placement: 3.6),
        Comp("murloc_plain", string.Empty, external: true, [("BG_MURLOC_1", "CORE")]),
    ];

    private static MetaComp Comp(string id, string tier, bool external, (string Id, string Status)[] cards, string[]? tribes = null, double placement = 0) =>
        new MetaComp(id, id, tier, "easy", tribes ?? [], [.. cards.Select(c => new MetaCompCard(c.Id, c.Status))], null, null, placement,
            new Dictionary<int, double> { [20] = placement }, new Dictionary<string, (int, double)>(StringComparer.Ordinal))
        {
            External = external,
        };

    private static BattlegroundsView View(string[] races) =>
        new(5, 3, 6, null, 30, 0, 3, false, false, false, [], races, true, [], [], [], [], null, 0, [], []);

    private static CardDb Cards()
    {
        const string json = """
            [
              { "id": "BG_ELEM_1", "dbfId": 1, "name": "Elemental One", "type": "MINION", "races": ["ELEMENTAL"], "techLevel": 2, "isBattlegroundsPoolMinion": true },
              { "id": "BG_ELEM_2", "dbfId": 2, "name": "Elemental Two", "type": "MINION", "races": ["ELEMENTAL"], "techLevel": 4, "isBattlegroundsPoolMinion": true, "battlegroundsPremiumDbfId": 3 },
              { "id": "BG_ELEM_2_G", "dbfId": 3, "name": "Elemental Two", "type": "MINION", "races": ["ELEMENTAL"], "techLevel": 4, "battlegroundsNormalDbfId": 2 },
              { "id": "BG_BEAST_1", "dbfId": 4, "name": "Beast One", "type": "MINION", "races": ["BEAST"], "techLevel": 3, "isBattlegroundsPoolMinion": true },
              { "id": "BG_BEAST_2", "dbfId": 5, "name": "Beast Two", "type": "MINION", "races": ["BEAST"], "techLevel": 1, "isBattlegroundsPoolMinion": true },
              { "id": "BG_ANY", "dbfId": 6, "name": "Anyone", "type": "MINION", "techLevel": 5, "isBattlegroundsPoolMinion": true },
              { "id": "BG_UNDEAD_1", "dbfId": 7, "name": "Undead One", "type": "MINION", "races": ["UNDEAD"], "techLevel": 2, "isBattlegroundsPoolMinion": true },
              { "id": "BG_PIRATE_1", "dbfId": 8, "name": "Pirate One", "type": "MINION", "races": ["PIRATE"], "techLevel": 3, "isBattlegroundsPoolMinion": true },
              { "id": "BG_MECH_1", "dbfId": 9, "name": "Mech One", "type": "MINION", "races": ["MECHANICAL"], "techLevel": 3, "isBattlegroundsPoolMinion": true },
              { "id": "BG_MURLOC_1", "dbfId": 10, "name": "Murloc One", "type": "MINION", "races": ["MURLOC"], "techLevel": 1, "isBattlegroundsPoolMinion": true },
              { "id": "BG_DUOS", "dbfId": 11, "name": "Duos One", "type": "MINION", "techLevel": 3, "isBattlegroundsPoolMinion": true, "isBattlegroundsDuosExclusive": true },
              { "id": "BG_GONE", "dbfId": 12, "name": "Rotated Out", "type": "MINION", "races": ["ELEMENTAL"], "techLevel": 3 },
              { "id": "BG_OTHER", "dbfId": 13, "name": "Other", "type": "MINION", "races": ["DEMON"], "techLevel": 3, "isBattlegroundsPoolMinion": true }
            ]
            """;
        return CardDb.Parse("enUS", new MemoryStream(Encoding.UTF8.GetBytes(json)));
    }
}
