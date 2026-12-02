using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Ongoing;

/// <summary>
/// Triggered effects of the BG37 pool (patch 37.2): shield loss (Hammer Hero, Light Generator), excess summons (Saronite
/// Colossus), Aberration summons (Tainted Tormentor, Erupting Eyestalk), Avenge (Vindictive Preacher, Ribbiting Magician,
/// Merciless Warden) and Deathrattle deaths (Shackled Shade). Every random pick is the first candidate; results are worked
/// out by hand in each comment.
/// </summary>
public sealed class Pool37TriggerTests
{
    private static SimMinion Wall => Minion(0, 1000, cardId: "W");

    private static List<(int, int)> Stats(IEnumerable<SimMinion> minions) => minions.Select(m => (m.Attack, m.Health)).ToList();

    private static string Describe(SimMinion m) => $"{m.CardId}{(m.Golden ? "(G)" : string.Empty)} {m.Attack}/{m.Health}";

    private static SimSide DeitySide(params SimMinion[] minions) => new(minions)
    {
        Extras = [Tokens.YShaarjId],
        Tags = new Dictionary<string, int> { [Deity.AttackTag] = 1, [Deity.HealthTag] = 1 },
    };

    // ------------------------------------------------------------------------------------------- shield loss

    [Theory]
    [InlineData(false, 2, 1, 5, 5)]
    [InlineData(true, 3, 2, 10, 10)]
    public void Hammer_hero_buffs_every_friendly_minion_after_a_shield_breaks(bool golden, int sAttack, int sHealth, int attack, int health)
    {
        // Their 1/3 hits S's shield: +1/+1 to all (S 2/2, Hero 5/5); S then kills it and takes 1 (2/1). Golden +2/+2.
        var hero = Minion(golden ? 8 : 4, golden ? 8 : 4, cardId: "BG37_019", tribes: Tribe.Mech, golden: golden);
        var result = Fight(Side(Minion(1, 1, Keyword.DivineShield, "S"), hero), Side(Minion(1, 3, cardId: "A")), oursFirst: false,
                           Effects(typeof(HammerHero)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal([(sAttack, sHealth), (attack, health)], Stats(result.Ours));
    }

    [Theory]
    [InlineData(false, "our Tavern spells now give +1 Attack extra")]
    [InlineData(true, "our Tavern spells now give +2 Attack extra")]
    public void Light_generator_raises_the_tavern_spell_attack_bonus_after_a_shield_breaks(bool golden, string line)
    {
        var generator = Minion(golden ? 12 : 6, golden ? 12 : 6, cardId: "BG37_178", tribes: Tribe.Mech, golden: golden);
        var result = Fight(Side(Minion(1, 1, Keyword.DivineShield, "S"), generator), Side(Minion(1, 3, cardId: "A")), oursFirst: false,
                           Effects(typeof(LightGenerator)));

        Assert.Equal([line], result.Lines("our Tavern spells"));
    }

    // ------------------------------------------------------------------------------------------- Saronite Colossus

    [Theory]
    [InlineData(false, 11, 110)]
    [InlineData(true, 21, 120)]
    public void Saronite_colossus_buffs_the_highest_health_minion_when_a_summon_does_not_fit(bool golden, int attack, int health)
    {
        // Seven minions: the test Rally's summon does not fit. The 1/100 summoner has the most Health: +10/+10 → 11/110, and
        // its hit then kills their 0/11 (golden +20/+20 → 21/120 kills a 0/21).
        var colossus = Minion(golden ? 8 : 4, golden ? 12 : 6, cardId: "BG37_039", tribes: Tribe.Undead, golden: golden);
        var ours = Side(Minion(1, 100, cardId: Pool37Test.RallySummon), colossus, Minion(1, 1), Minion(1, 1), Minion(1, 1), Minion(1, 1), Minion(1, 1));
        var result = Fight(ours, Side(Minion(0, attack, cardId: "W")), oursFirst: true, Effects(typeof(SaroniteColossus), typeof(RallySummonToken)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal((attack, health), Stats(result.Ours)[0]);
    }

    // ------------------------------------------------------------------------------------------- Aberration summons

    [Theory]
    [InlineData(false, 0, "BGFYM_002t 5/1", "BG37_049 5/9")]
    [InlineData(true, 0, "BGFYM_002t 8/1", "BG37_049(G) 9/18")]
    [InlineData(false, 5, "BGFYM_002t 7/1", "BG37_049 5/9")]
    public void Tainted_tormentor_gives_summoned_aberrations_attack(bool golden, int shown, string tentacle, string tormentor)
    {
        // Underrot Spawn dies: its 1/1 Tentacle gets +3 Attack from the Tormentor (4/1), then the Spawn's +1 Attack to all:
        // 5/1, Tormentor 5/9. Golden +6; an improved Tormentor showing 5 gives +5.
        var tormentor0 = Minion(golden ? 8 : 4, golden ? 18 : 9, cardId: "BG37_049", tribes: Tribe.Aberration, golden: golden) with { ScriptData1 = shown };
        var ours = Side(Minion(2, 2, cardId: "BG36_116", tribes: Tribe.Aberration, mechanics: CardMechanic.Deathrattle), tormentor0);
        var result = Fight(ours, Side(Minion(2, 2, cardId: "K"), Wall), oursFirst: false, Effects(typeof(UnderrotSpawn), typeof(TaintedTormentor)));

        Assert.Equal([tentacle, tormentor], result.Ours.Select(Describe));
    }

    [Theory]
    [InlineData(false, "BG37_050 4/7", "our Deity gets +2/+1 (3/2)")]
    [InlineData(true, "BG37_050(G) 7/14", "our Deity gets +4/+2 (5/3)")]
    public void Erupting_eyestalk_grows_with_the_deity_when_an_aberration_is_summoned(bool golden, string eyestalk, string deity)
    {
        // The Tentacle is summoned: Eyestalk +2/+1 (3/7) and the sleeping Deity +2/+1; then the Spawn's +1 Attack: 4/7.
        var ours = DeitySide(Minion(2, 2, cardId: "BG36_116", tribes: Tribe.Aberration, mechanics: CardMechanic.Deathrattle),
                             Minion(golden ? 2 : 1, golden ? 12 : 6, cardId: "BG37_050", tribes: Tribe.Aberration, golden: golden));
        var result = Fight(ours, Side(Minion(2, 2, cardId: "K"), Wall), oursFirst: false,
                           Effects(typeof(UnderrotSpawn), typeof(EruptingEyestalk), typeof(YShaarj)));

        Assert.Equal(eyestalk, Describe(result.Ours[1]));
        Assert.Contains(deity, result.Log);
    }

    [Theory]
    [InlineData(false, 11)]
    [InlineData(true, 14)]
    public void A_tormentor_summoned_in_combat_takes_the_number_of_a_tormentor_of_its_version(bool goldenNeighbour, int tokenAttack)
    {
        // The captured Tormentor shows +5 (golden: +10). At fight start a plain Tormentor without script data is summoned,
        // then a 1/1 Aberration. A plain neighbour lends its 5: 1 + 5 + 5 = 11. A golden one's doubled 10 is not lent: the copy
        // gives the printed 3, 1 + 10 + 3 = 14.
        var tormentor = Minion(goldenNeighbour ? 8 : 4, goldenNeighbour ? 18 : 9, cardId: "BG37_049", tribes: Tribe.Aberration, golden: goldenNeighbour)
            with { ScriptData1 = goldenNeighbour ? 10 : 5 };
        var result = Fight(Side(tormentor, Minion(0, 5, cardId: Pool37Test.StartSummonTormentor)), Side(Wall), oursFirst: true,
                           Effects(typeof(TaintedTormentor), typeof(StartSummonTormentorThenAberration)));

        Assert.Equal(tokenAttack, result.Ours.Single(m => m.CardId == "TEST_ABERRATION").Attack);
    }

    // ------------------------------------------------------------------------------------------- Avenge

    private static FightResult AvengeFight(SimSide ours, params Type[] effects) =>
        Fight(ours, Side(Minion(1, 1, cardId: "K"), Wall), oursFirst: false, Effects(effects));

    [Theory]
    [InlineData(false, 0, "our Deity gets +7/+7 (8/8)")]
    [InlineData(true, 0, "our Deity gets +14/+14 (15/15)")]
    [InlineData(false, 9, "our Deity gets +9/+9 (10/10)")]
    public void Vindictive_preacher_gives_the_deity_stats_on_avenge(bool golden, int shown, string line)
    {
        // Two deaths counted before capture; their K trades with F: the third.
        var preacher = Minion(golden ? 4 : 2, golden ? 14 : 7, cardId: "BG37_054", tribes: Tribe.Aberration, golden: golden)
            with { FriendlyDeathsBeforeCapture = 2, ScriptData1 = 3, ScriptData2 = shown };
        var result = AvengeFight(DeitySide(Minion(1, 1, cardId: "F"), preacher), typeof(VindictivePreacher), typeof(YShaarj));

        Assert.Contains(line, result.Log);
    }

    [Theory]
    [InlineData(false, "our Tavern spells now give +1/+2 extra")]
    [InlineData(true, "our Tavern spells now give +2/+4 extra")]
    public void Ribbiting_magician_raises_the_tavern_spell_bonus_on_avenge(bool golden, string line)
    {
        var magician = Minion(golden ? 8 : 4, golden ? 16 : 8, cardId: "BG37_323", tribes: Tribe.Beast, golden: golden) with { FriendlyDeathsBeforeCapture = 3 };
        var result = AvengeFight(Side(Minion(1, 1, cardId: "F"), magician), typeof(RibbitingMagician));

        Assert.Equal([line], result.Lines("our Tavern spells"));
    }

    [Fact]
    public void Merciless_warden_hits_the_highest_health_enemy_with_its_attack()
    {
        // The fourth death (F, traded with K) fires it: 5 damage to H 0/20, the highest-Health enemy, not L 0/15.
        var warden = Minion(5, 11, cardId: "BG37_510", tribes: Tribe.Aberration) with { FriendlyDeathsBeforeCapture = 3 };
        var result = Fight(Side(Minion(1, 1, cardId: "F"), warden), Side(Minion(1, 1, cardId: "K"), Minion(0, 15, cardId: "L"), Minion(0, 20, cardId: "H")),
                           oursFirst: false, Effects(typeof(MercilessWarden)));

        var hits = result.Log.Where(l => l.Contains(" from our BG37_510", StringComparison.Ordinal)).ToList();
        Assert.True(hits.Count > 0 && hits[0].StartsWith("their H ", StringComparison.Ordinal) && hits[0].Contains("takes 5", StringComparison.Ordinal),
                    string.Join(" | ", hits));
    }

    [Fact]
    public void Merciless_warden_deals_its_current_attack()
    {
        // A Warden buffed to 9 Attack hits H for 9, not the printed 5.
        var warden = Minion(5, 11, cardId: "BG37_510", tribes: Tribe.Aberration) with { Attack = 9, FriendlyDeathsBeforeCapture = 3 };
        var result = Fight(Side(Minion(1, 1, cardId: "F"), warden), Side(Minion(1, 1, cardId: "K"), Minion(0, 15, cardId: "L"), Minion(0, 20, cardId: "H")),
                           oursFirst: false, Effects(typeof(MercilessWarden)));

        var hit = result.Log.First(l => l.Contains(" from our BG37_510", StringComparison.Ordinal));
        Assert.StartsWith("their H ", hit, StringComparison.Ordinal);
        Assert.Contains("takes 9", hit, StringComparison.Ordinal);
    }

    [Fact]
    public void Golden_merciless_warden_picks_the_highest_health_enemy_again_for_the_second_hit()
    {
        // Golden 10/22: H 0/20 takes 10 (now 10), then L 0/15 has the most Health and takes the second 10.
        var warden = Minion(10, 22, cardId: "BG37_510", tribes: Tribe.Aberration, golden: true) with { FriendlyDeathsBeforeCapture = 3 };
        var result = Fight(Side(Minion(1, 1, cardId: "F"), warden), Side(Minion(1, 1, cardId: "K"), Minion(0, 15, cardId: "L"), Minion(0, 20, cardId: "H")),
                           oursFirst: false, Effects(typeof(MercilessWarden)));

        var hits = result.Log.Where(l => l.Contains(" takes 10 from our BG37_510", StringComparison.Ordinal)).Take(2).ToList();
        Assert.Equal(2, hits.Count);
        Assert.StartsWith("their H ", hits[0], StringComparison.Ordinal);
        Assert.StartsWith("their L ", hits[1], StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------- Shackled Shade

    [Theory]
    [InlineData(false, CardMechanic.Deathrattle, "U 3/1", "BG37_876 6/8")]
    [InlineData(true, CardMechanic.Deathrattle, "U 5/1", "BG37_876(G) 12/16")]
    [InlineData(false, CardMechanic.None, "U 1/1", "BG37_876 4/8")]
    public void Shackled_shade_gives_undead_attack_when_a_deathrattle_minion_dies(bool golden, CardMechanic dead, string undead, string shade)
    {
        // Their K trades with D: a Deathrattle minion, so Undead +2 Attack (golden +4); a plain D gives nothing.
        var ours = Side(Minion(1, 1, cardId: "D", mechanics: dead), Minion(1, 1, cardId: "U", tribes: Tribe.Undead),
                        Minion(golden ? 8 : 4, golden ? 16 : 8, cardId: "BG37_876", tribes: Tribe.Undead, golden: golden));
        var result = Fight(ours, Side(Minion(1, 1, cardId: "K"), Wall), oursFirst: false, Effects(typeof(ShackledShade)));

        Assert.Equal([undead, shade], result.Ours.Select(Describe));
    }
}
