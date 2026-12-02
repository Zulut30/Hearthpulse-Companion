using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Attack;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using Hearthpulse.Core.Battlegrounds.Effects.Spells;
using Hearthpulse.Tests.Sim.Timewarped;
using static Hearthpulse.Tests.Sim.Deaths.DeathsTestKit;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Ongoing;

/// <summary>
/// Pool minions that came back to the pool in patch 37.2 (TASK-2026-12-02 P4, AC12). Card text of HearthstoneJSON enUS
/// build 258741; each board is worked out by hand in its comment. Their Killer 20/1 attacks first and trades with our
/// first minion; their 0-Attack Wall then hurts nobody.
/// </summary>
public sealed class ReturnedPool37Tests
{
    private static SimMinion Card(string id, int attack, int health, Tribe tribes, bool golden, CardMechanic mechanics = CardMechanic.None) =>
        Minion(golden ? attack * 2 : attack, golden ? health * 2 : health, cardId: id, tribes: tribes, golden: golden, mechanics: mechanics);

    private static SimMinion Filler(string id) => Minion(1, 10, cardId: id);

    [Theory]
    [InlineData(false, "BG25_032 2/2", "P 3/12")]
    [InlineData(true, "BG25_032(G) 4/4", "P 5/14")]
    public void Peggy_buffs_another_pirate_when_a_card_is_added_to_the_hand(bool golden, string peggy, string pirate)
    {
        // A card comes when the first minion dies: P, the only other Pirate, gets +2/+2 (golden twice).
        var ours = Side(Minion(1, 1, cardId: "TEST_DR_GET_ONE"), Card("BG25_032", 2, 2, Tribe.Pirate, golden), Minion(1, 10, cardId: "P", tribes: Tribe.Pirate));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(PeggySturdybone), typeof(DeathrattleGetCards)));

        Assert.Equal([peggy, pirate], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, "bonus 0/0 gems 1/0")]
    [InlineData(true, "bonus 0/0 gems 2/0")]
    public void Prickly_piper_improves_the_blood_gems(bool golden, string probe)
    {
        var ours = Side(Card("BG26_160", 5, 1, Tribe.Quilboar, golden, CardMechanic.Deathrattle), Minion(0, 100, cardId: "TEST_PROBE_BONUS"));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(PricklyPiper), typeof(BonusProbe)));

        Assert.Equal(probe, result.Lines("bonus ")[0]);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 4)]
    public void Manasaber_summons_cublings(bool golden, int cublings)
    {
        var result = Fight(Side(Card("BG26_800", 4, 1, Tribe.Beast, golden, CardMechanic.Deathrattle)), Side(Killer(20, 1), Wall), oursFirst: false,
                           Only(typeof(Manasaber)));

        Assert.Equal(Times(cublings, "BG26_800t 0/1 Taunt"), Board(result.Ours));
    }

    [Theory]
    [InlineData(false, "Q 4/13")]
    [InlineData(true, "Q 7/16")]
    public void Three_lil_quilboar_plays_blood_gems_on_the_quilboar(bool golden, string quilboar)
    {
        // 3 Blood Gems of +1/+1 (golden 6) on Q, the only Quilboar left; X is not one.
        var ours = Side(Card("BG26_867", 3, 3, Tribe.Quilboar, golden, CardMechanic.Deathrattle), Minion(1, 10, cardId: "Q", tribes: Tribe.Quilboar),
                        Filler("X"));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(ThreeLilQuilboar)));

        Assert.Equal([quilboar, "X 1/10"], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, "BG30_124 4/8")]
    [InlineData(true, "BG30_124(G) 8/16")]
    public void Thundering_abomination_grows_when_an_undead_is_summoned(bool golden, string abomination)
    {
        // The dying Undead summons a 1/1 Undead: +2/+2 (golden +4/+4).
        var ours = Side(Minion(1, 1, cardId: "TEST_DR_A", tribes: Tribe.Undead), Card("BG30_124", 2, 6, Tribe.Undead, golden));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(ThunderingAbomination), typeof(DeathrattleSummonToken)));

        Assert.Equal(["TEST_DR_A_T 1/1", abomination], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, Tribe.Undead, "BG30_124 10/14")]
    [InlineData(true, Tribe.Undead, "BG30_124(G) 20/28")]
    [InlineData(false, Tribe.Beast, "BG30_124 2/6")]
    [InlineData(true, Tribe.Beast, "BG30_124(G) 4/12")]
    public void Thundering_abomination_grows_more_for_an_undead_that_does_not_fit(bool golden, Tribe summoned, string abomination)
    {
        // A full board: the dying minion summons two of its tribe; the first fits (an Undead: +2/+2), the second does not
        // (an Undead: +6/+6). Golden: +4/+4 and +12/+12. Two Beasts give nothing, the one that does not fit included.
        var ours = Side(Minion(1, 1, cardId: "TEST_DR_TWO", tribes: summoned), Card("BG30_124", 2, 6, Tribe.Undead, golden),
                        Filler("F1"), Filler("F2"), Filler("F3"), Filler("F4"), Filler("F5"));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(ThunderingAbomination), typeof(DeathrattleSummonToken)));

        Assert.Contains(abomination, Board(result.Ours));
    }

    [Theory]
    [InlineData(false, "BG30_129 6/12", "F1 3/12")]
    [InlineData(true, "BG30_129(G) 12/24", "F1 5/14")]
    public void Catacomb_crasher_buffs_the_warband_for_a_summon_that_does_not_fit(bool golden, string crasher, string filler)
    {
        // A full board: of the two summons the second does not fit, so every minion gets +2/+2 (golden +4/+4).
        var ours = Side(Minion(1, 1, cardId: "TEST_DR_TWO"), Card("BG30_129", 4, 10, Tribe.Undead, golden),
                        Filler("F1"), Filler("F2"), Filler("F3"), Filler("F4"), Filler("F5"));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(CatacombCrasher), typeof(DeathrattleSummonToken)));

        var board = Board(result.Ours);
        Assert.Contains(crasher, board);
        Assert.Contains(filler, board);
    }

    [Theory]
    [InlineData(false, "BGS_071 5/2 DivineShield")]
    [InlineData(true, "BGS_071(G) 10/4 DivineShield")]
    public void Deflect_o_bot_gains_attack_and_divine_shield_when_a_mech_is_summoned(bool golden, string bot)
    {
        var ours = Side(Minion(1, 1, cardId: "TEST_DR_A", tribes: Tribe.Mech), Card("BGS_071", 3, 2, Tribe.Mech, golden));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(DeflectOBot), typeof(DeathrattleSummonToken)));

        Assert.Equal(["TEST_DR_A_T 1/1", bot], Board(result.Ours));
    }

    [Fact]
    public void Deflect_o_bot_ignores_a_summon_that_is_not_a_mech()
    {
        var ours = Side(Minion(1, 1, cardId: "TEST_DR_A", tribes: Tribe.Beast), Card("BGS_071", 3, 2, Tribe.Mech, false));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(DeflectOBot), typeof(DeathrattleSummonToken)));

        Assert.Equal(["TEST_DR_A_T 1/1", "BGS_071 3/2"], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, "BG32_892 6/6", "D 2/11")]
    [InlineData(true, "BG32_892(G) 12/12", "D 3/12")]
    public void Dream_inquisitor_buffs_the_demons_for_each_tavern_spell(bool golden, string inquisitor, string demon)
    {
        // The caster's Rally casts a Tavern spell: Demons +1/+1 (golden twice), the Inquisitor included; X is no Demon.
        var ours = Side(Minion(1, 50, cardId: "TEST_RALLY_CAST"), Card("BG32_892", 5, 5, Tribe.Demon, golden), Minion(1, 10, cardId: "D", tribes: Tribe.Demon),
                        Filler("X"));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(DreamInquisitor), typeof(RallyCast)));

        Assert.Equal(["TEST_RALLY_CAST 1/50", inquisitor, demon, "X 1/10"], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, 0, 0, "BG33_826 9/8", "P 4/12")]
    [InlineData(true, 0, 0, "BG33_826(G) 18/16", "P 7/14")]
    [InlineData(false, 4, 4, "BG33_826 10/10", "P 5/14")]
    public void Wizened_captain_buffs_the_pirates_for_each_tavern_spell(bool golden, int scriptAttack, int scriptHealth, string captain, string pirate)
    {
        // Pirates +3/+2 (golden twice; the number from its script data when present, 4/4 here).
        var ours = Side(Minion(1, 50, cardId: "TEST_RALLY_CAST"), Card("BG33_826", 6, 6, Tribe.Pirate, golden) with { ScriptData1 = scriptAttack, ScriptData2 = scriptHealth },
                        Minion(1, 10, cardId: "P", tribes: Tribe.Pirate));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(WizenedCaptain), typeof(RallyCast)));

        Assert.Equal(["TEST_RALLY_CAST 1/50", captain, pirate], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, true, "R 4/53", "BG33_884 8/8", "X 4/13")]
    [InlineData(true, true, "R 7/56", "BG33_884(G) 16/16", "X 7/16")]
    [InlineData(false, false, "R 1/50", "BG33_884 5/5", "X 1/10")]
    public void Bloodsnout_warlord_plays_blood_gems_on_the_warband_when_a_rally_minion_attacks(bool golden, bool rally, string attacker, string warlord, string other)
    {
        // R attacks their 0/1: when R prints Rally, 3 Blood Gems of +1/+1 (golden 6) go on every friendly minion first.
        var ours = Side(Minion(1, 50, cardId: "R", mechanics: rally ? CardMechanic.Rally : CardMechanic.None), Card("BG33_884", 5, 5, Tribe.Quilboar, golden),
                        Filler("X"));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(BloodsnoutWarlord)));

        Assert.Equal([attacker, warlord, other], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, new[] { "M1", "M2" })]
    [InlineData(true, new[] { "M1", "M2", "M3" })]
    public void Kangors_apprentice_summons_plain_copies_of_the_first_mechs_that_died(bool golden, string[] copies)
    {
        // Their 10/100 kills the Taunt Mechs in turn (M1, buffed to 5/5, then M2 attacking, then M3); the Apprentice dies
        // attacking last and summons plain copies of the first 2 (golden 4: all three that died), printed 2/1, 3/1, 4/1.
        var ours = Side(Minion(2, 1, Keyword.Taunt, "M1", Tribe.Mech) with { Attack = 5, Health = 5, MaxHealth = 5 },
                        Minion(3, 1, Keyword.Taunt, "M2", Tribe.Mech), Minion(4, 1, Keyword.Taunt, "M3", Tribe.Mech),
                        Card("BGS_012", 3, 6, Tribe.None, golden, CardMechanic.Deathrattle));
        var result = Fight(ours, Side(Minion(10, 100, cardId: "E")), oursFirst: false, Only(typeof(KangorsApprentice)));

        var summoned = result.Lines("summoned our ");
        Assert.Equal(copies.Length, summoned.Count);
        for (var i = 0; i < copies.Length; i++)
        {
            Assert.StartsWith($"summoned our {copies[i]} {i + 2}/1 Taunt", summoned[i], StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Monstrous_macaw_triggers_the_left_most_other_deathrattle(bool golden, int times)
    {
        // The Macaw attacks their 0/1: A's deathrattle (left-most) runs once (golden twice), B's not.
        var ours = Side(Card("BGS_078", 4, 3, Tribe.Beast, golden, CardMechanic.Rally), Minion(0, 10, cardId: "TEST_DR_A", mechanics: CardMechanic.Deathrattle),
                        Minion(0, 10, cardId: "TEST_DR_B", mechanics: CardMechanic.Deathrattle));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(MonstrousMacaw), typeof(DeathrattleSummonToken)));

        Assert.Equal(times, result.Lines("summoned our TEST_DR_A_T").Count);
        Assert.Empty(result.Lines("summoned our TEST_DR_B_T"));
    }

    [Theory]
    [InlineData("BG26_148", "we get a random card")]
    [InlineData("BG32_891", "we get BG28_886")]
    [InlineData("BG33_809", "we get BG33_817")]
    [InlineData("BG34_694", "we get BG34_888")]
    [InlineData("BG35_143", "we get BG35_149")]
    [InlineData("BG35_432", "we get BG20_GEM_Taunt")]
    [InlineData("BGS_121", "we get a random card")]
    public void Returned_deathrattles_get_their_card_once_or_twice_golden(string id, string line)
    {
        foreach (var golden in new[] { false, true })
        {
            var result = Fight(Side(Card(id, 3, 3, Tribe.None, golden, CardMechanic.Deathrattle)), Side(Killer(20, 1), Wall), oursFirst: false,
                               Only(typeof(ReturnedGetOnDeathrattle)));

            Assert.Equal(golden ? 2 : 1, result.Lines(line).Count);
        }
    }

    [Theory]
    [InlineData("BG25_032")]
    [InlineData("BG26_160")]
    [InlineData("BG26_800")]
    [InlineData("BG26_867")]
    [InlineData("BG30_124")]
    [InlineData("BG30_129")]
    [InlineData("BG32_892")]
    [InlineData("BG33_826")]
    [InlineData("BG33_884")]
    [InlineData("BGS_012")]
    [InlineData("BGS_071")]
    [InlineData("BGS_078")]
    [InlineData("BG26_148")]
    [InlineData("BG32_891")]
    [InlineData("BG33_809")]
    [InlineData("BG34_694")]
    [InlineData("BG35_143")]
    [InlineData("BG35_432")]
    [InlineData("BGS_121")]
    public void The_minions_back_in_the_pool_are_registered_normal_and_golden(string id)
    {
        Assert.True(EffectRegistry.Default.Implements(id, golden: false));
        Assert.True(EffectRegistry.Default.Implements(id, golden: true));
    }
}
