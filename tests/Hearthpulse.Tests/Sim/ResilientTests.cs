using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// Resilient (season 15, patch 37.2): the keyword as the simulator carries it (contract C1.1 of TASK-2026-12-02) and its
/// damage rule (Fight.ResilientDamage). Checked against the Power.log of 2026-12-02 where it shows the case (line numbers
/// in the tests); the rest are assumptions of decision R3, as noted.
/// </summary>
public sealed class ResilientTests
{
    private const string Felhound = "BG37_005";

    [Fact]
    public void The_mechanic_and_the_printed_list_name_resilient()
    {
        Assert.Equal(Keyword.Resilient, Traits.KeywordsFromMechanics(["RESILIENT"]));
        Assert.True(Traits.PrintsResilient("BG37_005"));
        Assert.True(Traits.PrintsResilient("BG37_Giant_532_G"));
        // Timewarped Endurer gives Resilient; it does not print it.
        Assert.False(Traits.PrintsResilient("BG37_Giant_811"));
    }

    [Fact]
    public void A_reborn_copy_keeps_printed_resilient_but_not_a_gained_one()
    {
        var printed = SimMinion.Create("BG37_005", 1, 4, keywords: Keyword.Resilient | Keyword.Reborn);
        var gained = SimMinion.Create("X", 1, 4, keywords: Keyword.Reborn) with { Resilient = true };

        Assert.True(printed.Resilient);
        Assert.True(printed.RebornCopy().Resilient);
        Assert.Equal(Keyword.Resilient, printed.RebornCopy().Keywords);
        Assert.True(gained.Keywords.HasFlag(Keyword.Resilient));
        Assert.False(gained.RebornCopy().Resilient);
    }

    [Fact]
    public void A_captured_resilient_minion_keeps_it_through_the_fight()
    {
        var result = Fight(Side(Minion(1, 50, Keyword.Resilient, "R")), Side(Minion(0, 1)), oursFirst: true, Effects());

        var minion = Assert.Single(result.Ours);
        Assert.True(minion.Resilient);
        Assert.Equal(Keyword.Resilient, minion.Keywords);
    }

    [Fact]
    public void Resilient_is_given_and_removed_like_the_other_keywords()
    {
        var given = Fight(Side(Minion(0, 5, cardId: "GIVE_RESILIENT")), Side(Minion(0, 5)), oursFirst: true, Effects(typeof(GiveResilient)));
        var removed = Fight(Side(Minion(0, 5, cardId: "STRIP_RESILIENT")), Side(Minion(0, 5, Keyword.Resilient)), oursFirst: true, Effects(typeof(StripResilient)));

        Assert.True(Assert.Single(given.Theirs).Resilient);
        Assert.False(Assert.Single(removed.Theirs).Resilient);
    }

    [Fact]
    public void An_attacked_resilient_minion_takes_half_rounded_up_and_its_attacker_one()
    {
        // Their 5/5 attacks the Felhound 1/4: it takes 3, half rounded up, and stays at 1/1; the 5/5 takes 1 (log L951257: 7 -> 4).
        var result = Fight(Side(Minion(1, 4, Keyword.Resilient, Felhound)), Side(Minion(5, 5, cardId: "E")), oursFirst: false, Effects());

        Assert.Contains("our BG37_005 1/1 Resilient takes 3 from their E 5/5", result.Log);
        Assert.Contains("their E 5/4 takes 1 from our BG37_005 1/1 Resilient", result.Log);
    }

    [Fact]
    public void An_attacked_resilient_minion_dies_to_seven()
    {
        var result = Fight(Side(Minion(1, 4, Keyword.Resilient, Felhound)), Side(Minion(7, 7, cardId: "E")), oursFirst: false, Effects());

        Assert.Contains("our BG37_005 1/0 Resilient takes 4 from their E 7/7", result.Log);
        Assert.Empty(result.Ours);
    }

    [Fact]
    public void A_resilient_attacker_takes_the_full_damage()
    {
        // Log L951460: a Felhound attacking a 2-Attack minion takes 2.
        var result = Fight(Side(Minion(1, 10, Keyword.Resilient, Felhound)), Side(Minion(3, 10, cardId: "E")), oursFirst: true, Effects());

        Assert.Contains("our BG37_005 1/7 Resilient takes 3 from their E 3/9", result.Log);
    }

    [Fact]
    public void Damage_hooks_and_the_attack_outcome_see_the_halved_damage()
    {
        var result = Fight(Side(Minion(1, 10, Keyword.Resilient, "T_RES")), Side(Minion(5, 50, cardId: "T_HIT")), oursFirst: false,
                           Effects(typeof(DamageWatch), typeof(HitWatch)));

        Assert.Equal(["damaged 3", "friendly damaged 3", "dealt 3", "outcome 3"],
            new[] { "damaged ", "friendly damaged ", "dealt ", "outcome " }.Select(prefix => result.Lines(prefix)[0]));
    }

    [Fact]
    public void A_divine_shield_absorbs_the_halved_hit()
    {
        // Log L360386: an Apprentice of Sefin with Divine Shield and Resilient, attacked for 1422, shield takes 711.
        var result = Fight(Side(Minion(1, 10, Keyword.Resilient | Keyword.DivineShield, "T_RES")), Side(Minion(6, 50, cardId: "E")), oursFirst: false,
                           Effects(typeof(DamageWatch)));

        Assert.Equal("prevented 3", result.Lines("prevented ")[0]);
        Assert.Contains("our T_RES 1/10 Resilient loses Divine Shield", result.Log);
    }

    [Fact]
    public void A_golden_minion_that_prints_resilient_halves_twice()
    {
        // Log L1050279: golden Imp-erial attacked for 98 takes 25 (two KEYWORD_RESILIENT triggers: 49, then 25).
        var result = Fight(Side(Minion(2, 8, Keyword.Resilient, Felhound, golden: true)), Side(Minion(7, 50, cardId: "E")), oursFirst: false, Effects());

        Assert.Contains("our BG37_005(G) 2/6 Resilient takes 2 from their E 7/50", result.Log);
    }

    [Fact]
    public void A_golden_minion_that_gained_resilient_halves_once()
    {
        // Log L1049174: a golden Wrath Weaver that gained Resilient, attacked for 73, takes 37.
        var result = Fight(Side(Minion(2, 8, Keyword.Resilient, "X", golden: true)), Side(Minion(7, 50, cardId: "E")), oursFirst: false, Effects());

        Assert.Contains("our X(G) 2/4 Resilient takes 4 from their E 7/50", result.Log);
    }

    [Fact]
    public void Effect_damage_is_not_halved()
    {
        // Assumption (R3): "takes half damage when attacked"; the log of 2026-12-02 has no effect damage on a Resilient minion.
        var result = Fight(Side(Minion(0, 50, cardId: "T_PING")), Side(Minion(1, 10, Keyword.Resilient, Felhound)), oursFirst: true, Effects(typeof(Ping)));

        Assert.Contains("their BG37_005 1/6 Resilient takes 4 from our T_PING 0/50", result.Log);
    }

    [Fact]
    public void Deathrattle_damage_is_not_halved()
    {
        // Assumption (R3). Kaboom Bot hits the Felhound for 1 (halved: 1), dies, and its Deathrattle deals 4.
        var result = Fight(Side(Minion(1, 1, cardId: "BG_BOT_606", tribes: Tribe.Mech)), Side(Minion(1, 10, Keyword.Resilient, Felhound)), oursFirst: true);

        Assert.Contains(result.Log, line => line.StartsWith("their BG37_005 1/9 Resilient takes 1 from our BG_BOT_606", StringComparison.Ordinal));
        Assert.Contains(result.Log, line => line.StartsWith("their BG37_005 1/5 Resilient takes 4 from our BG_BOT_606", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_the_attacked_minion_halves_a_cleave()
    {
        // Assumption (R3): Blade Collector's neighbours are not attacked, so they take its full Attack.
        var result = Fight(
            Side(Minion(6, 50, cardId: "BG26_817")),
            Side(Minion(0, 20, Keyword.Resilient, "L"), Minion(0, 20, Keyword.Resilient, "T"), Minion(0, 20, cardId: "R")),
            oursFirst: true, picks: [1]);

        Assert.StartsWith("their T 0/17 Resilient takes 3 ", result.Lines("their T ")[0], StringComparison.Ordinal);
        Assert.StartsWith("their L 0/14 Resilient takes 6 ", result.Lines("their L ")[0], StringComparison.Ordinal);
        Assert.StartsWith("their R 0/14 takes 6 ", result.Lines("their R ")[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Keyword.Poisonous)]
    [InlineData(Keyword.Venomous)]
    public void Poison_kills_through_resilient(Keyword poison)
    {
        // Assumption (R3): the halved hit is still at least 1, so Poisonous and Venomous destroy the minion.
        var result = Fight(Side(Minion(1, 10, Keyword.Resilient, Felhound)), Side(Minion(1, 50, poison, "E")), oursFirst: false, Effects());

        Assert.Contains(result.Log, line => line.StartsWith("our BG37_005 1/0 Resilient takes 1 from their E", StringComparison.Ordinal));
        Assert.Empty(result.Ours);
    }

    [CardEffect("T_RES")]
    private sealed class DamageWatch : CombatEffect
    {
        public override void OnDamaged(Fight fight, Unit self, Unit? source, int amount) => fight.Trace($"damaged {amount}");

        public override void AfterFriendlyDamaged(Fight fight, Unit self, Unit damaged, Unit? source, int amount) => fight.Trace($"friendly damaged {amount}");

        public override void AfterFriendlyShieldPrevented(Fight fight, Unit self, Unit unit, Unit? source, int prevented) => fight.Trace($"prevented {prevented}");
    }

    [CardEffect("T_HIT")]
    private sealed class HitWatch : CombatEffect
    {
        public override void AfterFriendlyDealtDamage(Fight fight, Unit self, Unit dealer, Unit victim, int amount) => fight.Trace($"dealt {amount}");

        public override void AfterAttack(Fight fight, Unit self, Unit target, AttackOutcome outcome) => fight.Trace($"outcome {outcome.Damage}");
    }

    [CardEffect("T_PING")]
    private sealed class Ping : CombatEffect
    {
        public override void OnFightStart(Fight fight, Unit self) => fight.DealDamage(self, fight.Alive(self.Enemy)[0], 4);
    }

    [CardEffect("GIVE_RESILIENT")]
    private sealed class GiveResilient : CombatEffect
    {
        public override void OnFightStart(Fight fight, Unit self) => fight.GiveKeywords(fight.Alive(self.Enemy)[0], Keyword.Resilient);
    }

    [CardEffect("STRIP_RESILIENT")]
    private sealed class StripResilient : CombatEffect
    {
        public override void OnFightStart(Fight fight, Unit self) => fight.RemoveKeywords(fight.Alive(self.Enemy)[0], Keyword.Resilient);
    }
}
