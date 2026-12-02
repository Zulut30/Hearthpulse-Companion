using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Tests.Sim.Ongoing;
using static Hearthpulse.Tests.Sim.Deaths.DeathsTestKit;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Deaths;

/// <summary>
/// Deathrattles of the BG37 pool (patch 37.2): Land Upheaver, Underrot Infestor, U'cha the Mighty and the Unholy Ritual
/// enchantment. Their <see cref="DeathsTestKit.Killer"/> trades with the deathrattle minion, then only their 0-Attack wall is
/// left: the survivors are the board right after the deathrattle.
/// </summary>
public sealed class Deathrattles37Tests
{
    // ------------------------------------------------------------------------------------------- Land Upheaver

    [Theory]
    [InlineData(false, 0, 0, "E 3/3")]
    [InlineData(true, 0, 0, "E 5/5")]
    [InlineData(false, 5, 4, "E 6/5")]
    [InlineData(true, 5, 4, "E 11/9")]
    public void Land_upheaver_gives_elementals_its_shown_stats(bool golden, int shownAttack, int shownHealth, string elemental)
    {
        // +2/+2 to the Elemental (golden: twice); a Upheaver improved to 5/4 gives +5/+4 (golden twice). X is no Elemental.
        var upheaver = Minion(golden ? 16 : 8, golden ? 6 : 3, cardId: "BG37_014", tribes: Tribe.Elemental, golden: golden)
            with { ScriptData1 = shownAttack, ScriptData2 = shownHealth };
        var result = Fight(Side(upheaver, Minion(1, 1, cardId: "E", tribes: Tribe.Elemental), Minion(1, 1, cardId: "X")),
                           Side(Killer(golden ? 16 : 8, golden ? 6 : 3), Wall), false, Only(typeof(LandUpheaver)));

        Assert.Equal([elemental, "X 1/1"], Board(result.Ours));
    }

    [Fact]
    public void A_reborn_land_upheaver_keeps_the_players_improved_value()
    {
        // Log 2026-12-02: the reborn copy shows the same 18/18 as its source. Here 5/5: K1 trades with the Upheaver (E 6/6),
        // its reborn copy trades with K2: +5/+5 again, E 11/11 (the printed 2/2 would give 8/8).
        var upheaver = Minion(8, 3, Keyword.Reborn, "BG37_014", Tribe.Elemental) with { ScriptData1 = 5, ScriptData2 = 5 };
        var result = Fight(Side(upheaver, Minion(1, 1, cardId: "E", tribes: Tribe.Elemental)),
                           Side(Killer(8, 3), Killer(8, 1), Wall), false, Only(typeof(LandUpheaver)));

        Assert.Equal(["E 11/11"], Board(result.Ours));
    }

    // ------------------------------------------------------------------------------------------- Underrot Infestor

    [Fact]
    public void Underrot_infestor_summons_two_tentacles_with_its_attack()
    {
        // Two 1/1 Tentacles, each +6 Attack: 7/1.
        var result = Fight(Side(Minion(6, 4, cardId: "BG37_051", tribes: Tribe.Aberration), Minion(1, 1, cardId: "X")),
                           Side(Killer(6, 4), Wall), false, Only(typeof(UnderrotInfestor)));

        Assert.Equal(["BGFYM_002t 7/1", "BGFYM_002t 7/1", "X 1/1"], Board(result.Ours));
    }

    [Fact]
    public void Golden_underrot_infestor_summons_four_plain_tentacles_with_its_attack()
    {
        // Golden 12/8: four 1/1 Tentacles (the golden text says 1/1), each +12 Attack.
        var result = Fight(Side(Minion(12, 8, cardId: "BG37_051", tribes: Tribe.Aberration, golden: true)),
                           Side(Killer(12, 8), Wall), false, Only(typeof(UnderrotInfestor)));

        Assert.Equal(Times(4, "BGFYM_002t 13/1"), Board(result.Ours));
    }

    // ------------------------------------------------------------------------------------------- U'cha the Mighty

    [Theory]
    [InlineData(false, 0, "BG37_330t 2/2")]
    [InlineData(true, 0, "BG37_330t(G) 4/4")]
    [InlineData(false, 62, "BG37_330t 62/62")]
    public void Ucha_summons_a_monkey_with_its_shown_stats(bool golden, int shown, string monkey)
    {
        // The printed 2/2 (golden 4/4) Monkey, or the improved stats it shows (62/62 after 30 Tavern spells).
        var ucha = Minion(golden ? 8 : 4, golden ? 8 : 4, cardId: "BG37_330", tribes: Tribe.Beast, golden: golden)
            with { ScriptData1 = shown, ScriptData2 = shown };
        var result = Fight(Side(ucha), Side(Killer(golden ? 8 : 4, golden ? 8 : 4), Wall), false, Only(typeof(UchaTheMighty)));

        Assert.Equal([monkey], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, Pool37Test.CastAtStart, "BG37_330t 12/12")]
    [InlineData(true, Pool37Test.CastAtStart, "BG37_330t(G) 24/24")]
    [InlineData(false, Pool37Test.CastOtherAtStart, "BG37_330t 10/10")]
    public void A_tavern_spell_cast_in_combat_improves_uchas_monkey(bool golden, string caster, string monkey)
    {
        // Shown 10/10 (golden 20/20). A Tavern spell its side casts when the fight starts adds +2/+2 (golden +4/+4); a spell
        // that is not a Tavern spell adds nothing. Their Killer then trades with U'cha.
        var shown = golden ? 20 : 10;
        var ucha = Minion(golden ? 8 : 4, golden ? 8 : 4, cardId: "BG37_330", tribes: Tribe.Beast, golden: golden) with { ScriptData1 = shown, ScriptData2 = shown };
        var result = Fight(Side(ucha, Minion(0, 5, cardId: caster)), Side(Killer(golden ? 8 : 4, golden ? 8 : 4), Wall), false,
                           Only(typeof(UchaTheMighty), typeof(CastTavernSpellAtStart), typeof(CastOtherSpellAtStart)));

        Assert.Equal([monkey, $"{caster} 0/5"], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, 10, "BG37_330t 10/10", "BG37_330 4/4")]
    [InlineData(true, 20, "BG37_330t 2/2", "BG37_330(G) 8/8")]
    public void A_ucha_summoned_in_combat_takes_the_number_of_a_ucha_of_its_version(bool goldenNeighbour, int shown, string monkey, string neighbour)
    {
        // D's Deathrattle summons a plain U'cha without script data; it trades with their 4/4 and summons its Monkey. Next to a
        // plain U'cha showing 10/10 it shows 10/10 too; a golden one's doubled 20/20 is not lent: the printed 2/2.
        var ucha = Minion(goldenNeighbour ? 8 : 4, goldenNeighbour ? 8 : 4, cardId: "BG37_330", tribes: Tribe.Beast, golden: goldenNeighbour)
            with { ScriptData1 = shown, ScriptData2 = shown };
        var result = Fight(Side(Minion(1, 1, cardId: Pool37Test.DrSummonUcha), ucha), Side(Killer(1, 1), Killer(4, 4), Wall), false,
                           Only(typeof(UchaTheMighty), typeof(DrSummonUcha)));

        Assert.Equal([monkey, neighbour], Board(result.Ours));
    }

    // ------------------------------------------------------------------------------------------- Unholy Ritual

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    public void Unholy_ritual_gives_two_skeletons_per_enchantment(int enchantments, int skeletons)
    {
        var undead = Minion(1, 1, cardId: "U", tribes: Tribe.Undead) with { Enchantments = [.. Enumerable.Repeat("BG37_900e", enchantments)] };
        var result = Fight(Side(undead, Minion(1, 1, cardId: "X")), Side(Killer(1, 1), Wall), false, Only(typeof(UnholyRitual)));

        Assert.Equal([.. Times(skeletons, "BG_ICC_026t 1/1"), "X 1/1"], Board(result.Ours));
    }
}
