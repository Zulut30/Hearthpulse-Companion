using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using Hearthpulse.Core.Battlegrounds.Effects.Player;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// Prototype Builder (BG37_018) and the Ancestral Automaton family (BG_TTN_401, Auto Assembler BG32_172): the "Once you have
/// space each combat" summon (decision R7 of TASK-2026-12-02) and the Automaton count of the game. Their 1/1 kills our 0/1
/// Taunt first; then the Automaton, the only one of ours with Attack, kills it.
/// </summary>
public sealed class PrototypeBuilderTests
{
    private static readonly EffectRegistry Rules = Effects(typeof(PrototypeBuilder), typeof(AncestralAutomaton), typeof(AutoAssembler), typeof(AutoAssemblerGolden));

    private static SimMinion Builder(Keyword keywords = Keyword.None, int health = 50) =>
        Minion(0, health, keywords, PrototypeBuilder.Id, Tribe.Mech);

    private static SimMinion Filler(string id) => Minion(0, 50, cardId: id);

    /// <summary>A full board: the Taunt 0/1 that dies first, the given minions, then fillers up to seven.</summary>
    private static SimSide Full(params SimMinion[] minions) =>
        Side([Minion(0, 1, Keyword.Taunt, "V"), .. minions, .. Enumerable.Range(0, 6 - minions.Length).Select(i => Filler("F" + i))]);

    [Fact]
    public void The_owed_automaton_comes_once_right_of_the_builder_with_its_bonus_keywords()
    {
        // Power.log 2026-12-02 L1226743: the Builder at 5, the Automaton at 6 after a death left room.
        var result = Fight(Full(Builder(Keyword.Reborn | Keyword.Windfury)), Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Equal(["summoned our BG_TTN_401 3/4 at 1"], result.Lines("summoned our BG_TTN_401"));
        var automaton = Assert.Single(result.Ours, m => m.CardId == AncestralAutomaton.Id);
        Assert.True(automaton.Reborn);
        Assert.Equal(2, automaton.AttacksPerTurn);
        Assert.False(automaton.Taunt);
    }

    [Fact]
    public void A_dead_builder_gives_the_keywords_it_died_with_and_the_automaton_goes_to_the_right_end()
    {
        var ours = Side([Builder(Keyword.Taunt | Keyword.Venomous, health: 1), .. Enumerable.Range(0, 6).Select(i => Filler("F" + i))]);

        var result = Fight(ours, Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Equal(["summoned our BG_TTN_401 3/4 at 6"], result.Lines("summoned our BG_TTN_401"));
        var automaton = Assert.Single(result.Ours, m => m.CardId == AncestralAutomaton.Id);
        Assert.True(automaton.Taunt);
    }

    [Fact]
    public void Nothing_is_owed_when_the_builders_automaton_is_on_the_captured_board_or_there_was_room()
    {
        var captured = Minion(3, 4, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with { CreatorCardId = PrototypeBuilder.Id };
        var withCopy = Fight(Full(Builder(), captured), Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);
        var room = Fight(Side(Minion(0, 1, Keyword.Taunt, "V"), Builder(), Filler("F0")), Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Empty(withCopy.Lines("summoned"));
        Assert.Empty(room.Lines("summoned"));
    }

    [Fact]
    public void An_automaton_counts_the_ones_summoned_before_and_the_others_grow()
    {
        // The player enchantment counts 2 Automatons this game: the new one is 3/4 + 2 x 3/2 = 9/8, and the captured one
        // (shown 9/8 already) gets +3/+2 when it arrives (Power.log 2026-12-02 L1226743: 3/4 then 6/6 at a count of 1, and
        // another Automaton 5/5 to 8/7).
        var other = Minion(9, 8, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech);
        var ours = Full(Builder(), other) with
        {
            PlayerEnchantments = [new SimEnchantment(AncestralAutomaton.CountEnchantment) { ScriptData1 = 2 }],
        };

        var result = Fight(ours, Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Equal(["summoned our BG_TTN_401 9/8 at 1"], result.Lines("summoned our BG_TTN_401"));
        Assert.Contains(result.Ours, m => m.CardId == AncestralAutomaton.Id && (m.Attack, m.MaxHealth) == (12, 10));
    }

    [Fact]
    public void The_opponents_count_comes_from_the_automatons_it_shows()
    {
        // Their player enchantment is never captured; their Automaton shows BG_TTN_401e at +6 (two others): three summoned.
        var shown = Minion(9, 8, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with
        {
            EnchantmentValues = [new SimEnchantment(AncestralAutomaton.BonusEnchantment) { ScriptData1 = 6 }],
        };
        var theirs = Full(Builder(), shown);

        var result = Fight(Side(Minion(1, 1, cardId: "E")), theirs, oursFirst: true, Rules);

        Assert.Equal(["summoned their BG_TTN_401 12/10 at 1"], result.Lines("summoned their BG_TTN_401"));
    }

    [Fact]
    public void A_golden_builder_summons_a_golden_automaton()
    {
        var result = Fight(Full(Minion(0, 50, cardId: PrototypeBuilder.Id, tribes: Tribe.Mech, golden: true)), Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Equal(["summoned our BG_TTN_401(G) 6/8 at 1"], result.Lines("summoned our BG_TTN_401"));
    }

    [Fact]
    public void The_opponents_automaton_summoners_are_missing_input_while_their_count_is_hidden()
    {
        // Review m2: the opponent's count is their player enchantment, never captured. Without one of their Automatons showing
        // it, their Builder and Auto Assembler (also as a Magnetic enchantment) are "not simulated" with missing_input; with
        // one showing it they are simulated. Our own side reads the enchantment, and its absence means none summoned yet.
        var hidden = Side(Builder(), Minion(0, 1, cardId: AutoAssembler.Id, tribes: Tribe.Mech), Minion(0, 1, cardId: "HOST") with { Enchantments = ["BG32_172e"] },
                          Minion(0, 1, cardId: "HOST2") with { Enchantments = ["BG32_172_Ge"] });
        var shown = hidden with
        {
            Minions = [.. hidden.Minions, Minion(6, 6, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with
            {
                EnchantmentValues = [new SimEnchantment(AncestralAutomaton.BonusEnchantment) { ScriptData1 = 3 }],
            }],
        };

        var theirs = CombatSimulator.Explain(hidden, isOpponent: true, Rules);
        Assert.Equal(4, theirs.Count);
        Assert.All(theirs, item => Assert.Equal(UnsimulatedReason.MissingInput, item.Reason));
        Assert.Empty(CombatSimulator.Explain(shown, isOpponent: true, Rules));
        Assert.Empty(CombatSimulator.Explain(hidden, isOpponent: false, Rules));
        Assert.Equal(4, CombatSimulator.Run(Side(Minion(1, 1)), hidden, true, new SimOptions { Runs = 10, Effects = Rules }).Unsimulated);
    }

    [Fact]
    public void The_opponents_automaton_portrait_is_missing_input_while_their_count_is_hidden()
    {
        // QA Q8: the trinket goes the same way as the minions: their Portrait without a visible count is missing_input.
        var registry = Effects(typeof(AutomatonPortrait), typeof(AncestralAutomaton));
        var portrait = Side(Minion(1, 1)) with { Extras = ["BG30_MagicItem_303"] };

        var theirs = Assert.Single(CombatSimulator.Explain(portrait, isOpponent: true, registry));
        Assert.Equal((UnsimulatedReason.MissingInput, true), (theirs.Reason, theirs.Extra));
        Assert.Empty(CombatSimulator.Explain(portrait, isOpponent: false, registry));
    }

    [Fact]
    public void Auto_assembler_summons_an_automaton_in_its_slot_golden_and_magnetized_too()
    {
        // Their 1/1 kills the Taunt Assembler 0/1 first: the Automaton takes its slot.
        static FightResult Run(SimMinion assembler) =>
            Fight(Side(assembler, Filler("F0")), Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        var plain = Run(Minion(0, 1, Keyword.Taunt, AutoAssembler.Id, Tribe.Mech, mechanics: CardMechanic.Deathrattle));
        var golden = Run(Minion(0, 1, Keyword.Taunt, AutoAssembler.Id, Tribe.Mech, golden: true, mechanics: CardMechanic.Deathrattle));
        var magnetized = Run(Minion(0, 1, Keyword.Taunt, "HOST", Tribe.Mech) with { Enchantments = ["BG32_172e"] });
        var magnetizedGolden = Run(Minion(0, 1, Keyword.Taunt, "HOST", Tribe.Mech) with { Enchantments = ["BG32_172_Ge"] });

        Assert.Equal(["summoned our BG_TTN_401 3/4 at 0"], plain.Lines("summoned"));
        Assert.Equal(["summoned our BG_TTN_401(G) 6/8 at 0"], golden.Lines("summoned"));
        Assert.Equal(["summoned our BG_TTN_401 3/4 at 0"], magnetized.Lines("summoned"));
        Assert.Equal(["summoned our BG_TTN_401(G) 6/8 at 0"], magnetizedGolden.Lines("summoned"));
    }
}
