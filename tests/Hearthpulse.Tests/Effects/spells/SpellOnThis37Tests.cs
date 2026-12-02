using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects.Spells;
using Hearthpulse.Tests.Sim.Ongoing;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Spells;

/// <summary>
/// "Whenever / After you cast a spell on this" minions of the BG37 pool (patch 37.2): Ossifier, Surging Sanctifier (with
/// Sanctify) and Elder Moonbeast. The test Rally casts a spell on the minion under test whenever the 1/100 caster attacks.
/// Every random pick is the first candidate; results are worked out by hand in each comment.
/// </summary>
public sealed class SpellOnThis37Tests
{
    private static SimMinion Caster => Minion(1, 100, cardId: Pool37Test.CastOnTarget);

    private static List<(int, int)> Stats(IEnumerable<SimMinion> minions) => minions.Select(m => (m.Attack, m.Health)).ToList();

    // ------------------------------------------------------------------------------------------- Ossifier

    [Theory]
    [InlineData(false, 0, 3)]
    [InlineData(false, 2, 2)]
    [InlineData(true, 1, 2)]
    public void Ossifier_summons_skeletons_a_limited_number_of_times(bool golden, int left, int skeletons)
    {
        // The caster casts on it on every attack against their 0/1000; it summons a Skeleton per cast (golden two) while it
        // has triggers left: 3 without script data, else the captured count.
        var ossifier = Minion(golden ? 8 : 4, golden ? 8 : 4, cardId: "BG37_110", tribes: Tribe.Undead, golden: golden) with { ScriptData1 = left };
        var result = Fight(Side(Caster, ossifier), Side(Minion(0, 1000, cardId: "W")), oursFirst: true,
                           Effects(typeof(Ossifier), typeof(RallyCastOnTarget)));

        Assert.Equal(skeletons, result.Lines("summoned our BG_ICC_026t").Count);
    }

    // ------------------------------------------------------------------------------------------- Surging Sanctifier

    [Theory]
    [InlineData(false, 1, 5)]
    [InlineData(true, 2, 9)]
    public void Surging_sanctifier_casts_sanctify_after_a_spell_on_it(bool golden, int casts, int shieldedAttack)
    {
        // The cast on the Sanctifier resolves, then Sanctify: +4 Attack to D (Divine Shield), not to the others. Golden: twice.
        // The caster's 1 and the Sanctifier's hit kill their 0/5 (golden Sanctifier: 8).
        var sanctifier = Minion(golden ? 8 : 4, golden ? 16 : 8, cardId: "BG37_173", tribes: Tribe.Mech, golden: golden);
        var result = Fight(Side(Caster, sanctifier, Minion(1, 1, Keyword.DivineShield, "D")), Side(Minion(0, 5, cardId: "W")), oursFirst: true,
                           Effects(typeof(SurgingSanctifier), typeof(RallyCastOnTarget)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal(casts, result.Lines("we cast BG33_817").Count);
        Assert.Equal((shieldedAttack, 1), Stats(result.Ours)[2]);
        Assert.Equal((1, 100), Stats(result.Ours)[0]);
    }

    [Fact]
    public void Sanctify_adds_the_tavern_spell_bonus_to_both_parts()
    {
        // Tavern spell bonus +1/+1 (log 2026-12-02: a Sanctify then gave +5/+1): D 1/1 → 6/2.
        var ours = Side(Caster, Minion(4, 8, cardId: "BG37_173", tribes: Tribe.Mech), Minion(1, 1, Keyword.DivineShield, "D")) with
        {
            Tags = new Dictionary<string, int> { [TavernSpells.SpellAttackTag] = 1, [TavernSpells.SpellHealthTag] = 1 },
        };
        var result = Fight(ours, Side(Minion(0, 5, cardId: "W")), oursFirst: true, Effects(typeof(SurgingSanctifier), typeof(RallyCastOnTarget)));

        Assert.Equal((6, 2), Stats(result.Ours)[2]);
    }

    // ------------------------------------------------------------------------------------------- Elder Moonbeast

    [Theory]
    [InlineData(false, 11, 11, 3, 3)]
    [InlineData(true, 22, 22, 5, 5)]
    public void Elder_moonbeast_gives_beasts_stats_this_game_when_a_spell_is_cast_on_it(bool golden, int attack, int health, int beastAttack, int beastHealth)
    {
        // The cast on the Moonbeast: Beasts +2/+2 (golden +4/+4): Moonbeast and B; X is no Beast. The Moonbeast then kills
        // their 0/5.
        var moonbeast = Minion(golden ? 18 : 9, golden ? 18 : 9, cardId: "BG37_328", tribes: Tribe.Beast, golden: golden);
        var result = Fight(Side(Caster, moonbeast, Minion(1, 1, cardId: "B", tribes: Tribe.Beast), Minion(1, 1, cardId: "X")),
                           Side(Minion(0, 5, cardId: "W")), oursFirst: true, Effects(typeof(ElderMoonbeast), typeof(RallyCastOnTarget)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal([(1, 100), (attack, health), (beastAttack, beastHealth), (1, 1)], Stats(result.Ours));
    }
}
