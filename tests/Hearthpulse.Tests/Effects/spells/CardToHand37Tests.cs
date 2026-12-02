using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Spells;
using Hearthpulse.Core.Battlegrounds.Effects.Attack;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Spells;

/// <summary>
/// "Get a card" minions of the BG37 pool (patch 37.2): each card goes through Fight.AddToHand ("we get ..." in the trace).
/// The normal minion gets one card (Flying Monkey two), the golden one twice as many. Every random pick is the first
/// candidate.
/// </summary>
public sealed class CardToHand37Tests
{
    private static SimSide Wall => Side(Minion(0, 1000, cardId: "W"));

    /// <summary>Their killer (our minion's stats swapped) attacks first and trades with it: its Deathrattle runs, its Rally never does.</summary>
    private static FightResult Dies(SimMinion minion, Type effect) =>
        Fight(Side(minion), Side(Minion(minion.Health, minion.Attack, cardId: "KILLER"), Minion(0, 1000, cardId: "W")), oursFirst: false,
              Effects(effect));

    /// <summary>Our minion attacks their 0/hp once and kills it: its Rally runs once, nothing kills it.</summary>
    private static FightResult AttacksOnce(SimMinion minion, Type effect) =>
        Fight(Side(minion), Side(Minion(0, minion.Attack, cardId: "T")), oursFirst: true, Effects(effect));

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Nonchalant_napper_gets_a_tavern_spell_whenever_it_is_attacked(bool golden, int cards)
    {
        // Their 1/1 attacks the Napper (one card per attack), the Napper kills it.
        var napper = Minion(golden ? 12 : 6, golden ? 10 : 5, cardId: "BG37_006", tribes: Tribe.Demon, golden: golden) with { Resilient = true };
        var result = Fight(Side(napper), Side(Minion(1, 1, cardId: "A")), oursFirst: false, Effects(typeof(NonchalantNapper)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal(cards, result.Lines("we get a random card").Count);
    }

    [Fact]
    public void Nonchalant_napper_gets_nothing_when_another_minion_is_attacked()
    {
        // Their 1/1000 can only attack the Taunt neighbour.
        var ours = Side(Minion(0, 1000, Keyword.Taunt, "N"), Minion(6, 5, cardId: "BG37_006", tribes: Tribe.Demon));
        var result = Fight(ours, Side(Minion(1, 1000, cardId: "A")), oursFirst: false, Effects(typeof(NonchalantNapper)));

        Assert.Empty(result.Lines("we get"));
    }

    [Fact]
    public void The_opponents_napper_gets_its_card_too()
    {
        var result = Fight(Side(Minion(1, 1, cardId: "A")), Side(Minion(6, 5, cardId: "BG37_006", tribes: Tribe.Demon)), oursFirst: true,
                           Effects(typeof(NonchalantNapper)));

        Assert.Single(result.Lines("they get a random card"));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Effusive_dancer_gets_invocations_from_its_deathrattle(bool golden, int cards)
    {
        var result = Dies(Minion(golden ? 8 : 4, golden ? 8 : 4, cardId: "BG37_016", tribes: Tribe.Elemental, golden: golden), typeof(EffusiveDancer));

        Assert.Equal(cards, result.Lines("we get a random card").Count);
    }

    [Fact]
    public void Effusive_dancer_gets_one_from_a_triggered_battlecry_too()
    {
        // Timewarped Greenskeeper's Rally triggers the right-most Battlecry and Deathrattle: the Dancer's, one card each.
        var ours = Side(Minion(5, 9, cardId: "BG34_Giant_041", tribes: Tribe.Dragon),
                        Minion(4, 4, cardId: "BG37_016", tribes: Tribe.Elemental, mechanics: CardMechanic.Battlecry | CardMechanic.Deathrattle));
        var result = Fight(ours, Side(Minion(0, 5, cardId: "T")), oursFirst: true, Effects(typeof(EffusiveDancer), typeof(TimewarpedGreenskeeper)));

        Assert.Equal(2, result.Lines("we get a random card").Count);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Timeless_mount_gets_echoing_roars_from_its_deathrattle_and_its_rally(bool golden, int cards)
    {
        var mount = Minion(golden ? 8 : 4, golden ? 12 : 6, cardId: "BG37_304", tribes: Tribe.Dragon, golden: golden);

        Assert.Equal(cards, Dies(mount, typeof(TimelessMount)).Lines("we get BG28_814").Count);
        Assert.Equal(cards, AttacksOnce(mount, typeof(TimelessMount)).Lines("we get BG28_814").Count);
    }

    [Theory]
    [InlineData(false, 0, 2)]
    [InlineData(true, 0, 4)]
    [InlineData(false, 3, 3)]
    public void Flying_monkey_gets_bananas(bool golden, int shown, int cards)
    {
        var monkey = Minion(golden ? 8 : 4, golden ? 8 : 4, cardId: "BG37_326", tribes: Tribe.Beast, golden: golden) with { ScriptData1 = shown };

        Assert.Equal(cards, Dies(monkey, typeof(FlyingMonkey)).Lines("we get BG28_897").Count);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Great_direwolf_gets_goldrinns_blessings_on_rally(bool golden, int cards)
    {
        var wolf = Minion(golden ? 12 : 6, golden ? 12 : 6, cardId: "BG37_327", tribes: Tribe.Beast, golden: golden);

        Assert.Equal(cards, AttacksOnce(wolf, typeof(GreatDirewolf)).Lines("we get BG37_320").Count);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Ominous_ooze_gets_growing_oozes_from_its_deathrattle(bool golden, int cards)
    {
        var ooze = Minion(golden ? 10 : 5, golden ? 6 : 3, cardId: "BG37_514", tribes: Tribe.Aberration, golden: golden);

        Assert.Equal(cards, Dies(ooze, typeof(OminousOoze)).Lines("we get BG36_305").Count);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Sickly_ooze_gets_growing_oozes_on_rally(bool golden, int cards)
    {
        var ooze = Minion(golden ? 4 : 2, golden ? 8 : 4, cardId: "BG37_521", tribes: Tribe.Aberration, golden: golden);

        Assert.Equal(cards, AttacksOnce(ooze, typeof(SicklyOoze)).Lines("we get BG36_305").Count);
    }

    [Fact]
    public void Every_bg37_pool_effect_is_simulated_for_both_versions_and_both_sides()
    {
        // TASK-2026-12-02 P3: none of them reads the hand, so the opponent's are simulated too.
        string[] ids =
        [
            "BG37_014", "BG37_019", "BG37_034", "BG37_037", "BG37_039", "BG37_042", "BG37_049", "BG37_050", "BG37_051", "BG37_054",
            "BG37_110", "BG37_173", "BG37_178", "BG37_182", "BG37_323", "BG37_328", "BG37_330", "BG37_510", "BG37_876", "BG37_887",
            "BG37_888", "BG37_006", "BG37_008", "BG37_016", "BG37_180", "BG37_304", "BG37_324", "BG37_326", "BG37_327", "BG37_514",
            "BG37_521", "BG37_863", "BG37_886", "BG36_763",
        ];
        foreach (var id in ids)
        {
            Assert.True(EffectRegistry.Default.Implements(id, golden: false, isOpponent: true), id);
            Assert.True(EffectRegistry.Default.Implements(id, golden: true, isOpponent: true), id);
        }

        Assert.True(EffectRegistry.Default.Implements("BG37_900e", golden: false, isOpponent: true));
        // Cunning names no source for its copied Deathrattle in the capture: no effect, so a Chameleon carrying it stays
        // "not simulated" rather than silently doing nothing.
        Assert.False(EffectRegistry.Default.Implements("BG37_321e", golden: false));
    }
}
