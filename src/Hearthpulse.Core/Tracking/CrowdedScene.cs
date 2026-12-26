using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking.Counters;

namespace Hearthpulse.Core.Tracking;

/// <summary>
/// The overlay at its fullest: more counters than fit two rows, on top of the other made-up scenes. The renders draw it and
/// the tests check that no two panels meet on it, on 16:9 and 4:3, at overlay scales 1 and 1.6.
/// </summary>
public static class CrowdedScene
{
    private static readonly (string Id, string Value, string Card)[] Mine =
        [("corpses", "16", "RLK_060"), ("spells-cast", "5", "RLK_025"), ("minion-mana", "21/30", "BE_784"), ("dragons", "4", "EX1_561"), ("cards-played", "23", "CS2_029"), ("overload", "7", "EX1_238")];

    private static readonly (string Id, string Value, string Card)[] Theirs = [("cthun", "1/4", "BE_013"), ("friendly-deaths", "12", "CS2_182"), ("spells-holy", "6", "CS2_004"), ("jade", "9", "CFM_712")];

    private static readonly (string Id, string Value, string Card)[] Battlegrounds =
    [
        ("bg-blood-gem", "+3/+4", "BG20_GEM"), ("bg-elemental-tavern", "+12/+9", "BGS_104"), ("bg-undead", "+8", "BG25_011"), ("bg-tavern-spells", "+2/+3", "BG28_810"), ("bg-whelp", "+4/+4", "BG24_500"),
        ("bg-beetles", "+10/+10", "BG31_807"),
    ];

    /// <summary>A Constructed game with six counters of the player's and four of the opponent's.</summary>
    public static ConstructedView With(ConstructedView view, CardDb cards) => view with
    {
        Counters = [.. Mine.Select(c => Counter(c, Counters.Counters.All.First(d => d.Id == c.Id), opponent: false, cards)), .. Theirs.Select(c => Counter(c, Counters.Counters.All.First(d => d.Id == c.Id), opponent: true, cards))],
    };

    /// <summary>A Battlegrounds combat with six counters and the odds.</summary>
    public static BattlegroundsView With(BattlegroundsView view, CardDb cards) => view with
    {
        InCombat = true,
        CombatOdds = CombatOddsScene.Synthetic().CombatOdds,
        Counters = [.. Battlegrounds.Select(c => Counter(c, BattlegroundsCounters.All.First(d => d.Id == c.Id), opponent: false, cards))],
    };

    private static CounterView Counter((string Id, string Value, string Card) counter, CounterInfo definition, bool opponent, CardDb cards) =>
        new(counter.Id, definition.Title, counter.Value, null, opponent, counter.Card, definition.Description, [], true)
        {
            Counted = [new CounterCard(counter.Card, cards.NameOf(counter.Card), 2, null)],
        };
}
