using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Ongoing;

/// <summary>
/// "Whenever a friendly minion gains a Bonus Keyword" (Driftaway Djinni, Desert Duelist, Voidtouched Geopriestess) and
/// Defense Mechanism, which gives Divine Shield. The test Rally gives the right-most friendly minion Taunt and Divine
/// Shield at once (two gains, once: later Rallies give nothing new); their 0/1000 never attacks. Every random pick is the
/// first candidate; results are worked out by hand in each comment.
/// </summary>
public sealed class BonusKeywordTriggerTests
{
    private static SimSide Giver(SimMinion right) => Side(Minion(1, 100, cardId: Pool37Test.GiveTauntAndShield), right);

    private static SimSide Wall => Side(Minion(0, 1000, cardId: "W"));

    private static List<(int, int)> Stats(IEnumerable<SimMinion> minions) => minions.Select(m => (m.Attack, m.Health)).ToList();

    [Theory]
    [InlineData(false, 12, 13)]
    [InlineData(true, 24, 26)]
    public void Driftaway_djinni_grows_once_per_keyword_gained(bool golden, int attack, int health)
    {
        // Djinni 6/5 gains Taunt and Divine Shield: 2 × +3/+4 → 12/13. Golden 12/10: 2 × twice → 24/26.
        var djinni = Minion(golden ? 12 : 6, golden ? 10 : 5, cardId: "BG37_887", tribes: Tribe.Elemental, golden: golden);
        var result = Fight(Giver(djinni), Wall, oursFirst: true, Effects(typeof(DriftawayDjinni), typeof(RallyGiveTauntAndShield)));

        Assert.Equal((attack, health), Stats(result.Ours)[1]);
        Assert.True(result.Ours[1].Taunt && result.Ours[1].DivineShield);
    }

    [Fact]
    public void Driftaway_djinni_reads_its_numbers_from_script_data()
    {
        // Script data 2/2: 2 × +2/+2 → 10/9.
        var djinni = Minion(6, 5, cardId: "BG37_887", tribes: Tribe.Elemental) with { ScriptData1 = 2, ScriptData2 = 2 };
        var result = Fight(Giver(djinni), Wall, oursFirst: true, Effects(typeof(DriftawayDjinni), typeof(RallyGiveTauntAndShield)));

        Assert.Equal((10, 9), Stats(result.Ours)[1]);
    }

    [Theory]
    [InlineData(false, 13, 112, 18, 18)]
    [InlineData(true, 25, 124, 36, 36)]
    public void Desert_duelist_buffs_every_friendly_minion_per_keyword_gained(bool golden, int giverAttack, int giverHealth, int attack, int health)
    {
        // Two gains: 2 × +6/+6 to both (golden: 4 ×). Giver 1/100 → 13/112, Duelist 6/6 → 18/18.
        var duelist = Minion(golden ? 12 : 6, golden ? 12 : 6, cardId: "BG37_888", tribes: Tribe.Elemental, golden: golden);
        var result = Fight(Giver(duelist), Wall, oursFirst: true, Effects(typeof(DesertDuelist), typeof(RallyGiveTauntAndShield)));

        Assert.Equal([(giverAttack, giverHealth), (attack, health)], Stats(result.Ours));
    }

    [Theory]
    [InlineData(false, 5, 104, 9, 11)]
    [InlineData(true, 9, 108, 18, 22)]
    public void Voidtouched_geopriestess_plays_blood_gems_on_every_friendly_minion(bool golden, int giverAttack, int giverHealth, int attack, int health)
    {
        // Two gains, each 2 Blood Gems of +1/+1 on both minions: +4/+4 each. Golden: 4 gems a gain, +8/+8 each.
        var priestess = Minion(golden ? 10 : 5, golden ? 14 : 7, cardId: "BG37_034", tribes: Tribe.Quilboar, golden: golden);
        var result = Fight(Giver(priestess), Wall, oursFirst: true, Effects(typeof(VoidtouchedGeopriestess), typeof(RallyGiveTauntAndShield)));

        Assert.Equal([(giverAttack, giverHealth), (attack, health)], Stats(result.Ours));
    }

    [Fact]
    public void Voidtouched_geopriestess_uses_the_players_blood_gem_value()
    {
        // Blood Gem bonus +1/+1: each gem +2/+2, two gains × 2 gems: +8/+8. Giver 9/108, Priestess 13/15.
        var ours = Giver(Minion(5, 7, cardId: "BG37_034", tribes: Tribe.Quilboar)) with
        {
            Tags = new Dictionary<string, int> { ["BACON_BLOODGEMBUFFATKVALUE"] = 1, ["BACON_BLOODGEMBUFFHEALTHVALUE"] = 1 },
        };
        var result = Fight(ours, Wall, oursFirst: true, Effects(typeof(VoidtouchedGeopriestess), typeof(RallyGiveTauntAndShield)));

        Assert.Equal([(9, 108), (13, 15)], Stats(result.Ours));
    }

    [Fact]
    public void Defense_mechanism_shields_another_friendly_minion_when_attacked()
    {
        // Their 1/3 must attack the Taunt Mechanism: X gets Divine Shield first. The Mechanism's 3 kills the 1/3.
        var result = Fight(Side(Minion(3, 10, Keyword.Taunt, "BG37_182", Tribe.Mech), Minion(1, 1, cardId: "X")),
                           Side(Minion(1, 3, cardId: "A")), oursFirst: false, Effects(typeof(DefenseMechanism)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal([(3, 9), (1, 1)], Stats(result.Ours));
        Assert.True(result.Ours[1].DivineShield);
        Assert.False(result.Ours[0].DivineShield);
    }

    [Fact]
    public void Defense_mechanism_gives_nothing_when_another_minion_is_attacked()
    {
        // Their 1/1000 can only attack the Taunt neighbour (shielded, so X would be the only candidate); the Mechanism (no
        // Taunt here) is never attacked, X keeps no shield.
        var ours = Side(Minion(0, 1000, Keyword.Taunt | Keyword.DivineShield, "N"), Minion(3, 10, cardId: "BG37_182", tribes: Tribe.Mech),
                        Minion(0, 5, cardId: "X"));
        var result = Fight(ours, Side(Minion(1, 1000, cardId: "A")), oursFirst: false, Effects(typeof(DefenseMechanism)));

        Assert.False(result.Ours.Single(m => m.CardId == "X").DivineShield);
    }

    [Fact]
    public void Golden_defense_mechanism_shields_two_minions_that_have_none()
    {
        // Golden: two different friendly minions; Z already has a shield, so X and Y get one without a random pick.
        var ours = Side(Minion(6, 20, Keyword.Taunt, "BG37_182", Tribe.Mech, golden: true), Minion(1, 1, cardId: "X"),
                        Minion(1, 1, Keyword.DivineShield, "Z"), Minion(1, 1, cardId: "Y"));
        var result = Fight(ours, Side(Minion(1, 6, cardId: "A")), oursFirst: false, Effects(typeof(DefenseMechanism)));

        Assert.Equal(1, result.Outcome);
        Assert.All(result.Ours.Skip(1), m => Assert.True(m.DivineShield));
    }

    [Fact]
    public void A_shield_from_defense_mechanism_is_a_gained_bonus_keyword()
    {
        // The Djinni gets the shield: +3/+4 → 9/9.
        var ours = Side(Minion(3, 10, Keyword.Taunt, "BG37_182", Tribe.Mech), Minion(6, 5, cardId: "BG37_887", tribes: Tribe.Elemental));
        var result = Fight(ours, Side(Minion(1, 3, cardId: "A")), oursFirst: false, Effects(typeof(DefenseMechanism), typeof(DriftawayDjinni)));

        Assert.Equal((9, 9), Stats(result.Ours)[1]);
    }
}
