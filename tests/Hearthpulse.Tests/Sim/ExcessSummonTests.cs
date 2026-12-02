using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using Hearthpulse.Core.Battlegrounds.Effects.Player;
using Hearthpulse.Core.Battlegrounds.Effects.Timewarped;
using Hearthpulse.Tests.Sim.Timewarped;
using static Hearthpulse.Tests.Sim.Deaths.DeathsTestKit;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// <see cref="Fight.ExcessSummon"/>: the minion that did not fit, for "whenever you summon a minion that doesn't fit" (Thundering
/// Abomination needs its tribe), set only while those hooks run. On a full board every summon of a multi-summon is tried, so
/// each one that does not fit is its own excess summon (<see cref="Fight.SummonsOnFullBoard"/>; real log 2026-12-02,
/// L1364267: Catacomb Crasher twice per Unholy Ritual).
/// </summary>
public sealed class ExcessSummonTests
{
    [Fact]
    public void Hooks_see_the_minion_that_did_not_fit_and_nothing_after_them()
    {
        // A full board: T_OVER tries to summon an Undead at the start of the fight; T_WATCH reads what did not fit.
        var ours = Side([Minion(0, 5, cardId: "T_OVER"), Minion(0, 5, cardId: "T_WATCH"), .. Enumerable.Range(0, 5).Select(i => Minion(0, 5, cardId: "F" + i))]);

        var result = Fight(ours, Side(Minion(0, 5)), oursFirst: true, Effects(typeof(Overflow), typeof(Watch)));

        Assert.Equal(["excess U Undead"], result.Lines("excess "));
        Assert.Equal(["after: none"], result.Lines("after: "));
    }

    [Theory]
    [InlineData("T_AT")]
    [InlineData("T_KIT")]
    [InlineData("T_ORDER")]
    [InlineData("T_ALL")]
    public void Each_minion_of_a_multi_summon_that_does_not_fit_is_its_own_excess_summon(string helper)
    {
        // A full board: the helper tries two summons at the start of the fight; neither fits, and the hook runs for each,
        // naming that minion.
        var ours = Side([Minion(0, 5, cardId: helper), Minion(0, 5, cardId: "T_WATCH"), .. Enumerable.Range(0, 5).Select(i => Minion(0, 5, cardId: "F" + i))]);

        var result = Fight(ours, Side(Minion(0, 5)), oursFirst: true, Effects(typeof(TwoSummons), typeof(Watch)));

        var expected = helper is "T_ORDER" or "T_ALL" ? new[] { "excess U1 Undead", "excess U2 Beast" } : ["excess U1 Undead", "excess U1 Undead"];
        Assert.Equal(expected, result.Lines("excess "));
    }

    /// <summary>
    /// A full board after the deathrattle minion's own summon took its slot: its Unholy Ritual ("Summon two 1/1 Skeletons")
    /// then summons two excess Undead.
    /// </summary>
    private static SimSide FullAfterRitual(SimMinion watched, string ritual = "BG37_900e", params string[] extras) =>
        Side([Minion(1, 1, cardId: "TEST_DR_A") with { Enchantments = [ritual] }, watched,
              .. Enumerable.Range(1, 5).Select(i => Minion(1, 10, cardId: "F" + i))]) with { Extras = extras };

    private static readonly Type[] RitualEffects = [typeof(DeathrattleSummonToken), typeof(UnholyRitual), typeof(TwoBeastsEnchantment)];

    [Theory]
    [InlineData(false, "BG30_129 8/14", "F1 5/14")]
    [InlineData(true, "BG30_129(G) 16/28", "F1 9/18")]
    public void Catacomb_crasher_counts_both_skeletons_of_an_unholy_ritual_that_do_not_fit(bool golden, string crasher, string filler)
    {
        // Two excess Skeletons: two triggers of +2/+2 (golden +4/+4) on every minion (one trigger gave 6/12 before).
        var watched = Minion(golden ? 8 : 4, golden ? 20 : 10, cardId: "BG30_129", tribes: Tribe.Undead, golden: golden);
        var result = Fight(FullAfterRitual(watched), Side(Killer(20, 1), Wall), oursFirst: false, Only([typeof(CatacombCrasher), .. RitualEffects]));

        var board = Board(result.Ours);
        Assert.Contains(crasher, board);
        Assert.Contains(filler, board);
    }

    [Theory]
    [InlineData(false, "BG37_900e", "BG30_124 14/18")]
    [InlineData(true, "BG37_900e", "BG30_124(G) 28/36")]
    [InlineData(false, "TEST_ENCH_TWO_BEASTS", "BG30_124 2/6")]
    public void Thundering_abomination_counts_each_undead_that_does_not_fit(bool golden, string ritual, string abomination)
    {
        // Two excess Skeletons: +6/+6 twice (golden +12/+12 twice). Two excess Beasts: nothing.
        var watched = Minion(golden ? 4 : 2, golden ? 12 : 6, cardId: "BG30_124", tribes: Tribe.Undead, golden: golden);
        var result = Fight(FullAfterRitual(watched, ritual), Side(Killer(20, 1), Wall), oursFirst: false,
                           Only([typeof(ThunderingAbomination), .. RitualEffects]));

        Assert.Contains(abomination, Board(result.Ours));
    }

    [Theory]
    [InlineData(false, "H 21/120")]
    [InlineData(true, "H 41/140")]
    public void Saronite_colossus_buffs_the_highest_health_minion_once_per_minion_that_does_not_fit(bool golden, string highest)
    {
        // Two excess Skeletons: H, the minion with the most Health, gets +10/+10 twice (golden +20/+20 twice).
        var board = FullAfterRitual(Minion(golden ? 8 : 4, golden ? 12 : 6, cardId: "BG37_039", tribes: Tribe.Undead, golden: golden));
        var ours = board with { Minions = [.. board.Minions.Take(6), Minion(1, 100, cardId: "H")] };
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only([typeof(SaroniteColossus), .. RitualEffects]));

        Assert.Contains(highest, Board(result.Ours));
    }

    [Fact]
    public void Mug_of_the_sire_gives_attack_once_per_minion_that_does_not_fit()
    {
        // "Whenever you would summon a minion that doesn't fit": two excess Skeletons, +5 Attack twice.
        var result = Fight(FullAfterRitual(Minion(1, 10, cardId: "W"), extras: "BG30_MagicItem_438t"), Side(Killer(20, 1), Wall), oursFirst: false,
                           Only([typeof(MugOfTheSire), .. RitualEffects]));

        Assert.Contains("F1 11/10", Board(result.Ours));
    }

    [CardEffect("T_OVER")]
    private sealed class Overflow : CombatEffect
    {
        public override void OnFightStart(Fight fight, Unit self)
        {
            fight.Summon(self.Side, Minion(1, 1, cardId: "U", tribes: Tribe.Undead), self.Side.Count);
            fight.Trace($"after: {fight.ExcessSummon?.CardId ?? "none"}");
        }
    }

    [CardEffect("T_WATCH")]
    private sealed class Watch : CombatEffect
    {
        public override void OnSummonDidNotFit(Fight fight, Unit self) => fight.Trace($"excess {fight.ExcessSummon?.CardId} {fight.ExcessSummon?.Tribes}");
    }

    /// <summary>Two summons through each multi-summon helper: Fight.SummonAt with a count, TimewarpedKit.Summon, DeathKit.SummonInOrder, SummonOrder.SummonAll.</summary>
    [CardEffect("T_AT")]
    [CardEffect("T_KIT")]
    [CardEffect("T_ORDER")]
    [CardEffect("T_ALL")]
    private sealed class TwoSummons : CombatEffect
    {
        private static readonly SimMinion Undead = Minion(1, 1, cardId: "U1", tribes: Tribe.Undead);
        private static readonly SimMinion Beast = Minion(1, 1, cardId: "U2", tribes: Tribe.Beast);

        public override void OnFightStart(Fight fight, Unit self)
        {
            switch (self.CardId)
            {
                case "T_AT": fight.SummonAt(self, Undead, 2); break;
                case "T_KIT": TimewarpedKit.Summon(fight, self, Undead, 2); break;
                case "T_ORDER": DeathKit.SummonInOrder(fight, self, [Undead, Beast]); break;
                default: SummonOrder.SummonAll(fight, self, [Undead, Beast]); break;
            }
        }
    }

    /// <summary>An enchantment "Deathrattle: Summon two 1/1 Beasts."</summary>
    [CardEffect("TEST_ENCH_TWO_BEASTS")]
    private sealed class TwoBeastsEnchantment : CombatEffect
    {
        public override void Deathrattle(Fight fight, Unit self) => fight.SummonAt(self, Minion(1, 1, cardId: "BEAST", tribes: Tribe.Beast), 2);
    }
}
