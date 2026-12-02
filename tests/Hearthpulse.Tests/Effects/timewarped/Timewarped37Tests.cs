using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Attack;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using Hearthpulse.Core.Battlegrounds.Effects.Timewarped;
using static Hearthpulse.Tests.Sim.Deaths.DeathsTestKit;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Timewarped;

/// <summary>
/// The Timewarped minions of patch 37.2 and the changed Timewarped Goldrinn (TASK-2026-12-02 P4, AC12). Card text of
/// HearthstoneJSON enUS build 258741; each board is worked out by hand in its comment. Their Killer 20/1 attacks first and
/// trades with our first (or Taunt) minion; their 0-Attack Wall then hurts nobody.
/// </summary>
public sealed class Timewarped37Tests
{
    private static Dictionary<string, int> SpellBonus(int attack, int health) =>
        new() { ["TAVERN_SPELL_ATTACK_INCREASE"] = attack, ["TAVERN_SPELL_HEALTH_INCREASE"] = health };

    /// <summary>A side with a sleeping Y'Shaarj of 3/2 (player tags), four friendly Aberration deaths awaken it.</summary>
    private static SimSide DeitySide(params SimMinion[] minions) =>
        new(minions)
        {
            Extras = [Tokens.YShaarjId],
            Tags = new Dictionary<string, int> { ["BACON_OLD_GOD_ATTACK"] = 3, ["BACON_OLD_GOD_HEALTH"] = 2 },
        };

    private static SimMinion Aberration(string id, int attack = 0, int health = 1) => Minion(attack, health, cardId: id, tribes: Tribe.Aberration);

    private static SimMinion Card(string id, int attack, int health, Tribe tribes, bool golden, CardMechanic mechanics = CardMechanic.None,
                                  Keyword keywords = Keyword.None) =>
        Minion(golden ? attack * 2 : attack, golden ? health * 2 : health, keywords, id, tribes, golden, mechanics);

    private static int Count(FightResult result, string prefix) => result.Lines(prefix).Count;

    [Theory]
    [InlineData(false, "B 7/14")]
    [InlineData(true, "B 13/18")]
    public void Timewarped_goldrinn_casts_goldrinns_blessing_with_the_tavern_spell_bonus(bool golden, string beast)
    {
        // AC12: the Tavern spell bonus is +2/+1, so each Goldrinn's Blessing gives the Beasts +3/+2: twice → B 7/14; the
        // golden one casts it four times → 13/18. The plain minion N gets nothing.
        var ours = Side(Card("BG34_Giant_362", 6, 6, Tribe.Beast, golden, CardMechanic.Deathrattle),
                        Minion(1, 10, cardId: "B", tribes: Tribe.Beast), Minion(1, 10, cardId: "N")) with { Tags = SpellBonus(2, 1) };
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(TimewarpedGoldrinn)));

        Assert.Equal([beast, "N 1/10"], Board(result.Ours));
        Assert.Equal(golden ? 4 : 2, Count(result, "we cast BG37_320"));
    }

    [Theory]
    [InlineData(false, "B 2/11", "BG37_Giant_303 5/13")]
    [InlineData(true, "B 3/12", "BG37_Giant_303(G) 10/26")]
    public void Cage_gnawer_casts_goldrinns_blessing_when_another_beast_attacks(bool golden, string beast, string gnawer)
    {
        // B attacks their 0/1 first: the Gnawer casts the Blessing (golden twice), +1/+1 to both Beasts, then B kills it.
        var ours = Side(Minion(1, 10, cardId: "B", tribes: Tribe.Beast), Card("BG37_Giant_303", 4, 12, Tribe.Beast, golden));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedCageGnawer)));

        Assert.Equal([beast, gnawer], Board(result.Ours));
    }

    [Fact]
    public void Cage_gnawer_attacking_casts_nothing()
    {
        var result = Fight(Side(Card("BG37_Giant_303", 4, 12, Tribe.Beast, false)), Side(Minion(0, 1, cardId: "W")), oursFirst: true,
                           Only(typeof(TimewarpedCageGnawer)));

        Assert.Equal(["BG37_Giant_303 4/12"], Board(result.Ours));
        Assert.Empty(result.Lines("we cast "));
    }

    [Theory]
    [InlineData(false, "summoned our BGFYM_011 5/3")]
    [InlineData(true, "summoned our BGFYM_011 7/4")]
    public void Soldier_gives_the_stats_it_gains_to_the_deity(bool golden, string deity)
    {
        // Their 20/100 kills the first Aberration, whose deathrattle gives our minions +2/+1: the Soldier passes +2/+1
        // (golden double, +4/+2) to the sleeping Y'Shaarj 3/2. The other three Aberrations die after it: Y'Shaarj awakens
        // with 5/3 (golden 7/4).
        var ours = DeitySide(Aberration("TEST_DR_BUFF_ALL"), Card("BG37_Giant_521", 4, 6, Tribe.Aberration, golden),
                             Aberration("AB3"), Aberration("AB4"));
        var result = Fight(ours, Side(Minion(20, 100, cardId: "E")), oursFirst: false,
                           Only(typeof(TimewarpedSoldier), typeof(YShaarj), typeof(DeathrattleBuffAll)));

        Assert.Single(result.Log, l => l.StartsWith(deity, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, 0, 0, "summoned our BGFYM_011 7/6")]
    [InlineData(true, 0, 0, "summoned our BGFYM_011 11/10")]
    [InlineData(false, 6, 5, "summoned our BGFYM_011 9/7")]
    public void Converter_gives_the_deity_its_shown_bonus(bool golden, int scriptAttack, int scriptHealth, string deity)
    {
        // The Converter dies first: Y'Shaarj 3/2 gets +4/+4 (golden +8/+8; improved +6/+5 from its script data), then the
        // other three Aberrations die and it awakens.
        var converter = Card("BG37_Giant_528", 7, 5, Tribe.Aberration, golden, CardMechanic.Deathrattle)
            with { ScriptData1 = scriptAttack, ScriptData2 = scriptHealth };
        var result = Fight(DeitySide(converter, Aberration("AB2"), Aberration("AB3"), Aberration("AB4")), Side(Minion(20, 100, cardId: "E")),
                           oursFirst: false, Only(typeof(TimewarpedConverter), typeof(YShaarj)));

        Assert.Single(result.Log, l => l.StartsWith(deity, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, false, "summoned our BGFYM_011 10/9")]
    [InlineData(true, false, "summoned our BGFYM_011 31/30")]
    [InlineData(false, true, "summoned our BGFYM_011 12/14")]
    public void Spawn_of_nzoth_gives_its_maximum_stats_to_the_deity(bool golden, bool buffedAndDamaged, string deity)
    {
        // The Spawn 7/7 dies first: Y'Shaarj 3/2 gets +7/+7 (golden 14/14 doubled: +28/+28). A Spawn at 9 Attack and 5 of 12
        // Health gives its maximum, +9/+12.
        var spawn = Card("BG37_Giant_531", 7, 7, Tribe.Aberration, golden, CardMechanic.Deathrattle);
        if (buffedAndDamaged)
        {
            spawn = spawn with { Attack = 9, Health = 5, MaxHealth = 12 };
        }

        var result = Fight(DeitySide(spawn, Aberration("AB2"), Aberration("AB3"), Aberration("AB4")), Side(Minion(40, 100, cardId: "E")),
                           oursFirst: false, Only(typeof(TimewarpedSpawnOfNZoth), typeof(YShaarj)));

        Assert.Single(result.Log, l => l.StartsWith(deity, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, "TEST_BC_GROW 2/11")]
    [InlineData(true, "TEST_BC_GROW 3/12")]
    public void Rylak_triggers_the_battlecries_of_its_neighbours_when_it_dies(bool golden, string neighbour)
    {
        // The Killer must hit the Taunt Rylak; its deathrattle triggers the "gain +1/+1" Battlecries of the minions left and
        // right of it (golden twice). The minion further right is not adjacent.
        var grow = Minion(1, 10, cardId: "TEST_BC_GROW");
        var ours = Side(grow, Card("BG37_Giant_300", 6, 4, Tribe.Beast, golden, CardMechanic.Deathrattle, Keyword.Taunt), grow, grow);
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(TimewarpedRylak), typeof(BattlecryGrow)));

        Assert.Equal([neighbour, neighbour, "TEST_BC_GROW 1/10"], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    public void Bubblebot_makes_a_printed_divine_shield_next_to_it_take_more_hits(bool golden, int holds)
    {
        // Their 1/100 keeps hitting P (pick 0). P prints Divine Shield, so it had it before the Start of Combat: the shield
        // holds 2 more hits (golden 3). Q shows a shield it does not print (the Bubblebot's): it breaks on the first hit.
        var ours = Side(Minion(0, 10, Keyword.DivineShield, "P"), Card("BG37_Giant_172", 0, 8, Tribe.Mech, golden),
                        Minion(0, 10, cardId: "Q") with { DivineShield = true });
        var result = Fight(ours, Side(Minion(1, 100, cardId: "E")), oursFirst: false, Only(typeof(TimewarpedBubblebot)));

        Assert.Equal(holds, result.Log.Count(l => l.StartsWith("P ", StringComparison.Ordinal) && l.Contains("Divine Shield holds", StringComparison.Ordinal)));
        Assert.DoesNotContain(result.Log, l => l.StartsWith("Q ", StringComparison.Ordinal) && l.Contains("Divine Shield", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, 0, 0, "bonus 1/1 gems 0/0")]
    [InlineData(true, 0, 0, "bonus 2/2 gems 0/0")]
    [InlineData(false, 3, 4, "bonus 3/4 gems 0/0")]
    public void Contortionist_rally_raises_the_tavern_spell_bonus(bool golden, int scriptAttack, int scriptHealth, string bonus)
    {
        var contortionist = Card("BG37_Giant_806", 3, 5, Tribe.Murloc, golden, CardMechanic.Rally) with { ScriptData1 = scriptAttack, ScriptData2 = scriptHealth };
        var result = Fight(Side(contortionist, Minion(0, 100, cardId: "TEST_PROBE_BONUS")), Side(Minion(0, 100, cardId: "W")), oursFirst: true,
                           Only(typeof(TimewarpedContortionist), typeof(BonusProbe)));

        Assert.Equal(bonus, result.Lines("bonus ")[0]);
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 5)]
    public void Endurer_gives_resilient_to_the_first_minions_a_blood_gem_is_played_on(bool golden, int count)
    {
        // The first attacker plays a Blood Gem on each other minion, A to E then the Endurer: the first 3 (golden 6: all
        // five) become Resilient.
        var ours = Side(Minion(1, 50, cardId: "TEST_RALLY_GEM"), Minion(0, 10, cardId: "A"), Minion(0, 10, cardId: "B"), Minion(0, 10, cardId: "C"),
                        Minion(0, 10, cardId: "D"), Card("BG37_Giant_811", 5, 9, Tribe.Quilboar, golden));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedEndurer), typeof(RallyGemOthers)));

        var resilient = result.Ours.Where(m => m.Resilient).Select(m => m.CardId).ToList();
        Assert.Equal(new[] { "A", "B", "C", "D", "BG37_Giant_811" }.Take(count), resilient);
    }

    [Fact]
    public void A_minion_the_endurer_made_resilient_takes_half_damage_when_attacked()
    {
        // The first attacker's Blood Gem makes the Taunt A Resilient; their 7/100 then attacks A and deals 4 (7 halved,
        // rounded up), not 7.
        var ours = Side(Minion(1, 50, cardId: "TEST_RALLY_GEM"), Minion(0, 10, Keyword.Taunt, "A"), Card("BG37_Giant_811", 5, 9, Tribe.Quilboar, false));
        var result = Fight(ours, Side(Minion(7, 100, cardId: "E")), oursFirst: true, Only(typeof(TimewarpedEndurer), typeof(RallyGemOthers)));

        var hit = result.Lines("our A ").First(l => l.Contains(" takes ", StringComparison.Ordinal));
        Assert.Contains(" takes 4 from ", hit, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, 0, "A 1/13")]
    [InlineData(true, 0, "A 1/16")]
    [InlineData(false, 5, "A 1/15")]
    public void Sergeant_gives_the_other_minions_health(bool golden, int script, string minion)
    {
        var sergeant = Card("BG37_Giant_820", 8, 5, Tribe.Undead, golden, CardMechanic.Deathrattle) with { ScriptData1 = script };
        var result = Fight(Side(sergeant, Minion(1, 10, cardId: "A")), Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(TimewarpedSergeant)));

        Assert.Equal([minion], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, "summoned our BG37_Giant_822 8/5")]
    [InlineData(true, "summoned our BG37_Giant_822(G) 16/10")]
    public void Nightmare_gives_another_undead_a_deathrattle_that_summons_a_nightmare(bool golden, string summoned)
    {
        // The Killer hits the Taunt Nightmare (pick 0): the Taunt Undead U gets the deathrattle. U then dies attacking K2 and
        // summons a Timewarped Nightmare (golden: a golden one), whose own deathrattle finds no other Undead.
        var ours = Side(Card("BG37_Giant_822", 8, 5, Tribe.Undead, golden, CardMechanic.Deathrattle, Keyword.Taunt),
                        Minion(1, 1, Keyword.Taunt, "U", Tribe.Undead), Minion(1, 10, cardId: "X"));
        var result = Fight(ours, Side(Killer(20, 1), Minion(5, 100, cardId: "K2")), oursFirst: false, Only(typeof(TimewarpedNightmare)));

        Assert.Single(result.Lines("summoned our BG37_Giant_822"));
        Assert.StartsWith(summoned, result.Lines("summoned our BG37_Giant_822")[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Nightmare_without_another_undead_gives_nothing()
    {
        var ours = Side(Card("BG37_Giant_822", 8, 5, Tribe.Undead, false, CardMechanic.Deathrattle), Minion(1, 10, cardId: "X"));
        var result = Fight(ours, Side(Killer(20, 1), Minion(5, 100, cardId: "K2")), oursFirst: false, Only(typeof(TimewarpedNightmare)));

        Assert.Empty(result.Lines("summoned our "));
    }

    [Theory]
    [InlineData(false, "B 3/12", "M 3/12")]
    [InlineData(true, "B 5/14", "M 5/14")]
    public void Phalanx_buffs_one_minion_of_each_type(bool golden, string beast, string mech)
    {
        // Beast: B (one type) before BM (two); Mech: M before BM. BM gets nothing, the untyped N neither.
        var ours = Side(Card("BG37_Giant_894", 5, 5, Tribe.All, golden, CardMechanic.Deathrattle), Minion(1, 10, cardId: "B", tribes: Tribe.Beast),
                        Minion(1, 10, cardId: "M", tribes: Tribe.Mech), Minion(1, 10, cardId: "BM", tribes: Tribe.Beast | Tribe.Mech), Minion(1, 10, cardId: "N"));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(TimewarpedPhalanx)));

        Assert.Equal([beast, mech, "BM 1/10", "N 1/10"], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 4)]
    public void Amalgadon_summons_plants(bool golden, int plants)
    {
        var result = Fight(Side(Card("BG37_Giant_900", 8, 8, Tribe.All, golden, CardMechanic.Deathrattle)), Side(Killer(20, 1), Wall), oursFirst: false,
                           Only(typeof(TimewarpedAmalgadon)));

        Assert.Equal(Times(plants, "BG_UNG_999t2t1 1/1"), Board(result.Ours));
    }

    [Theory]
    [InlineData(false, "BG37_176 12/2")]
    [InlineData(true, "BG37_176(G) 24/9")]
    public void Hardlight_gains_the_attack_a_friendly_divine_shield_prevented(bool golden, string hardlight)
    {
        // Their 5/1 hits the shielded Taunt S: 5 prevented → Hardlight +5 Attack (golden +10). It then kills the 5/1 and
        // takes 5.
        var ours = Side(Minion(0, 10, Keyword.Taunt | Keyword.DivineShield, "S"), Card("BG37_176", 7, 7, Tribe.Mech, golden));
        var result = Fight(ours, Side(Minion(5, 1, cardId: "E")), oursFirst: false, Only(typeof(TimewarpedHardlight)));

        Assert.Equal(["S 0/10 Taunt", hardlight], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, "BG37_181 12/5")]
    [InlineData(true, "BG37_181(G) 24/10")]
    public void Mecherel_gains_divine_shield_after_another_minion_loses_one(bool golden, string mecherel)
    {
        // Their 1/1 breaks S's shield: the Mecherel gains Divine Shield, which then takes the 1/1's hit back when it kills
        // it (full Health).
        var ours = Side(Minion(0, 10, Keyword.Taunt | Keyword.DivineShield, "S"), Card("BG37_181", 12, 5, Tribe.Mech | Tribe.Murloc, golden));
        var result = Fight(ours, Side(Minion(1, 1, cardId: "E")), oursFirst: false, Only(typeof(TimewarpedMecherel)));

        Assert.Equal(["S 0/10 Taunt", mecherel], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, 3, new[] { "BG37_515 12/4" })]
    [InlineData(true, 3, new[] { "BG37_515(G) 24/8" })]
    [InlineData(false, 1, new string[0])]
    public void Our_replicator_discards_two_cards_to_summon_a_replicator(bool golden, int handSize, string[] board)
    {
        var hand = Enumerable.Range(0, handSize).Select(i => Minion(1, 1, cardId: "H" + i)).ToArray();
        var ours = Side(Card("BG37_515", 12, 4, Tribe.Aberration, golden, CardMechanic.Deathrattle)) with { Hand = hand };
        var result = Fight(ours, Side(Killer(30, 1), Wall), oursFirst: false, Only(typeof(TimewarpedReplicator)));

        Assert.Equal(board, Board(result.Ours));
    }

    [Fact]
    public void The_opponents_replicator_is_not_simulated_and_reads_no_hand()
    {
        // AC12/AC18: the opponent's hand is hidden, so their Replicator stays "not simulated" (missing_input) and its
        // deathrattle summons nothing in a fight.
        Assert.False(EffectRegistry.Default.Implements("BG37_515", golden: false, isOpponent: true));
        Assert.True(EffectRegistry.Default.Implements("BG37_515", golden: false, isOpponent: false));
        Assert.True(CombatRelevance.IsUnsimulated("BG37_515", false, combatRelevant: true, grantedEffect: false, [], isOpponent: true, EffectRegistry.Default));

        var theirs = Side(Card("BG37_515", 12, 4, Tribe.Aberration, false, CardMechanic.Deathrattle) with { HasUnsimulatedEffect = true });
        var item = Assert.Single(CombatSimulator.Explain(theirs, isOpponent: true));
        Assert.Equal(UnsimulatedReason.MissingInput, item.Reason);

        var result = Fight(Side(Minion(30, 100, cardId: "K")), theirs, oursFirst: true, Only(typeof(TimewarpedReplicator)));
        Assert.Empty(result.Lines("summoned their "));
    }

    [Theory]
    [InlineData(false, 2, "bonus 5/5 gems 0/0")]
    [InlineData(true, 2, "bonus 10/10 gems 0/0")]
    [InlineData(false, 3, null)]
    [InlineData(false, 0, null)]
    public void Cutlassier_mission_raises_the_tavern_spell_bonus_when_the_last_card_comes(bool golden, int left, string? bonus)
    {
        // Two cards come when TEST_DR_GET_TWO dies. With 2 left the mission ends (+5/+5, golden +10/+10); with 3 left it
        // does not; with 0 (done before the fight) nothing happens.
        var ours = Side(Minion(1, 1, cardId: "TEST_DR_GET_TWO"), Card("BG37_516", 6, 5, Tribe.Pirate, golden) with { ScriptData1 = left },
                        Minion(0, 100, cardId: "TEST_PROBE_BONUS"));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false,
                           Only(typeof(TimewarpedCutlassier), typeof(DeathrattleGetCards), typeof(BonusProbe)));

        var raised = result.Lines("bonus ").Where(l => !l.StartsWith("bonus 0/0", StringComparison.Ordinal)).Distinct().ToList();
        List<string> expected = bonus is null ? [] : [bonus];
        Assert.Equal(expected, raised);
    }

    [Theory]
    [InlineData(false, "TEST_RALLY_CAST 4/53", "BG34_Giant_015 9/15")]
    [InlineData(true, "TEST_RALLY_CAST 7/56", "BG34_Giant_015(G) 18/30")]
    public void Hooktail_gives_the_warband_three_three_for_each_tavern_spell(bool golden, string caster, string hooktail)
    {
        var ours = Side(Minion(1, 50, cardId: "TEST_RALLY_CAST"), Card("BG34_Giant_015", 6, 12, Tribe.Dragon | Tribe.Pirate, golden));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedHooktail), typeof(RallyCast)));

        Assert.Equal([caster, hooktail], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, "TEST_RALLY_SPELL_RIGHT 2/51", "BG37_Giant_896 7/7")]
    [InlineData(true, "TEST_RALLY_SPELL_RIGHT 3/52", "BG37_Giant_896(G) 14/14")]
    public void Reflector_casts_the_spell_again_on_the_minion_left_of_its_target(bool golden, string caster, string reflector)
    {
        // The caster's spell gives T +1/+1; the Reflector casts it on the caster, left of T (golden twice). Its own cast
        // does not set it off again, so A, left of the caster, gets nothing.
        var ours = Side(Minion(0, 10, cardId: "A"), Minion(1, 50, cardId: "TEST_RALLY_SPELL_RIGHT"), Minion(0, 10, cardId: "T"),
                        Card("BG37_Giant_896", 7, 7, Tribe.None, golden));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedReflector), typeof(RallySpellOnRight)));

        Assert.Equal(["A 0/10", caster, "T 1/11", reflector], Board(result.Ours));
    }

    [Fact]
    public void Breakout_gets_one_lockbox_a_fight()
    {
        // Its Rally on every attack: only the first one adds a Lockbox, the others make it open sooner.
        var result = Fight(Side(Card("BG37_Giant_230", 5, 4, Tribe.Pirate, false, CardMechanic.Rally | CardMechanic.Deathrattle)),
                           Side(Minion(0, 100, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedBreakout)));

        Assert.Single(result.Lines("we get BG36_520t"));
    }

    [Theory]
    [InlineData("BG37_Giant_302", "we get BG37_320", false)]
    [InlineData("BG37_Giant_302", "we get BG37_320", true)]
    [InlineData("BG37_Giant_400", "we get BG37_311", false)]
    [InlineData("BG37_Giant_400", "we get BG37_311", true)]
    [InlineData("BG37_Giant_535", "we get BG36_303", false)]
    [InlineData("BG37_Giant_535", "we get BG36_303", true)]
    [InlineData("BG37_Giant_816", "we get a random card", false)]
    [InlineData("BG37_Giant_816", "we get a random card", true)]
    [InlineData("BG37_Giant_830", "we get BG37_894", false)]
    [InlineData("BG37_Giant_830", "we get BG37_894", true)]
    public void Timewarped_deathrattles_get_their_card(string id, string line, bool golden)
    {
        var result = Fight(Side(Card(id, 3, 3, Tribe.None, golden, CardMechanic.Deathrattle)), Side(Killer(20, 1), Wall), oursFirst: false,
                           Only(typeof(Timewarped37GetOnDeathrattle), typeof(TimewarpedMount)));

        Assert.Equal(golden ? 2 : 1, Count(result, line));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Mount_rally_gets_a_dragonstorm(bool golden, int cards)
    {
        var result = Fight(Side(Card("BG37_Giant_400", 5, 7, Tribe.Dragon, golden, CardMechanic.Rally)), Side(Minion(0, 1, cardId: "W")), oursFirst: true,
                           Only(typeof(TimewarpedMount)));

        Assert.Equal(cards, Count(result, "we get BG37_311"));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 4)]
    public void Rot_gets_growing_oozes_for_two_spells_on_it(bool golden, int oozes)
    {
        // Every attack of the caster casts a spell on the Rot; only the first two get Growing Oozes (golden 2 each).
        var ours = Side(Minion(1, 50, cardId: "TEST_RALLY_SPELL_RIGHT"), Card("BG37_Giant_524", 5, 6, Tribe.Aberration, golden));
        var result = Fight(ours, Side(Minion(0, 1000, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedRot), typeof(RallySpellOnRight)));

        Assert.Equal(oozes, Count(result, "we get BG36_305"));
    }

    // ------------------------------------------------------------------ QA and review round (P4: M1, m1, m2, m5, Q3-Q6)

    [Theory]
    [InlineData(false, "bonus 1/0 gems 0/0")]
    [InlineData(true, "bonus 2/0 gems 0/0")]
    public void Sabercat_raises_the_tavern_spell_attack_when_a_friendly_deathrattle_minion_dies(bool golden, string bonus)
    {
        // Their 5/100 kills D (a Deathrattle minion): +1 Attack to the Tavern spell bonus (golden +2). N, without a
        // Deathrattle, dies next attacking it: nothing more.
        var ours = Side(Minion(1, 1, cardId: "D", mechanics: CardMechanic.Deathrattle), Minion(1, 1, cardId: "N"),
                        Card("BG37_Giant_823", 10, 6, Tribe.Beast, golden), Minion(0, 100, cardId: "TEST_PROBE_BONUS"));
        var result = Fight(ours, Side(Minion(5, 100, cardId: "K")), oursFirst: false, Only(typeof(TimewarpedSabercat), typeof(BonusProbe)));

        Assert.Equal([bonus], result.Lines("bonus ").Where(l => !l.StartsWith("bonus 0/0", StringComparison.Ordinal)).Distinct());
    }

    [Fact]
    public void Sabercat_ignores_a_minion_without_a_deathrattle()
    {
        var ours = Side(Minion(1, 1, cardId: "N"), Card("BG37_Giant_823", 10, 6, Tribe.Beast, false), Minion(0, 100, cardId: "TEST_PROBE_BONUS"));
        var result = Fight(ours, Side(Minion(5, 100, cardId: "K")), oursFirst: false, Only(typeof(TimewarpedSabercat), typeof(BonusProbe)));

        Assert.All(result.Lines("bonus "), line => Assert.StartsWith("bonus 0/0", line, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, 1, "gems 1/1")]
    [InlineData(true, 2, "gems 2/2")]
    public void Geomancer_avenge_gets_blood_gems_and_improves_them(bool golden, int gems, string improved)
    {
        // Five friendly 1/1s die to their 1/100: Avenge (5) gets a Blood Gem (golden 2) and the gems give an extra +1/+1
        // (golden +2/+2).
        var ours = Side([.. Enumerable.Range(1, 5).Select(i => Minion(1, 1, cardId: "A" + i)), Card("BG34_Giant_305", 0, 9, Tribe.Quilboar, golden),
                         Minion(0, 100, cardId: "TEST_PROBE_BONUS")]);
        var result = Fight(ours, Side(Minion(1, 100, cardId: "E")), oursFirst: true, Only(typeof(TimewarpedGeomancer), typeof(BonusProbe)));

        Assert.Equal(gems, Count(result, "we get BG20_GEM"));
        Assert.Contains(result.Lines("bonus "), line => line.EndsWith(improved, StringComparison.Ordinal));
        Assert.DoesNotContain(result.Lines("bonus "), line => line.EndsWith(golden ? "gems 4/4" : "gems 2/2", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, "BG34_Giant_581 5/8")]
    [InlineData(true, "BG34_Giant_581(G) 10/16")]
    public void Hyena_gains_two_three_or_four_six_golden_when_a_friendly_beast_dies(bool golden, string hyena)
    {
        var ours = Side(Minion(1, 1, Keyword.Taunt, "B", Tribe.Beast), Card("BG34_Giant_581", 3, 5, Tribe.Beast, golden));
        var result = Fight(ours, Side(Killer(5, 1), Wall), oursFirst: false, Only(typeof(TimewarpedHyena)));

        Assert.Equal([hyena], Board(result.Ours));
    }

    [Theory]
    [InlineData(false, 4, 23)]
    [InlineData(true, 8, 26)]
    public void Saurolisk_grows_four_three_or_eight_six_golden_after_a_friendly_deathrattle(bool golden, int attack, int health)
    {
        // The Sewer Rat trades with the 1/1: its Deathrattle triggers once and the Saurolisk 0/20 grows once.
        var rat = Minion(1, 1, cardId: Tokens.SewerRatId, tribes: Tribe.Beast, mechanics: CardMechanic.Deathrattle);
        var result = Fight(Side(rat, Minion(0, 20, cardId: "BG34_Giant_202", tribes: Tribe.Beast, golden: golden)), Side(Minion(1, 1, cardId: "W")));

        var saurolisk = Assert.Single(result.Ours, m => m.CardId == "BG34_Giant_202");
        Assert.Equal((attack, health), (saurolisk.Attack, saurolisk.Health));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Golden_and_normal_breakout_get_one_lockbox_a_fight(bool golden)
    {
        var result = Fight(Side(Card("BG37_Giant_230", 5, 4, Tribe.Pirate, golden, CardMechanic.Rally | CardMechanic.Deathrattle)),
                           Side(Minion(0, 100, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedBreakout)));

        Assert.Single(result.Lines("we get BG36_520t"));
    }

    [Fact]
    public void Sergeant_triggered_while_it_lives_buffs_only_the_other_minions()
    {
        // The Macaw's Rally triggers the left-most other Deathrattle, the living Sergeant's: the Macaw and X get +3 Health, the
        // Sergeant nothing ("your other minions").
        var ours = Side(Minion(4, 3, cardId: "BGS_078", tribes: Tribe.Beast, mechanics: CardMechanic.Rally),
                        Card("BG37_Giant_820", 8, 5, Tribe.Undead, false, CardMechanic.Deathrattle), Minion(1, 10, cardId: "X"));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(MonstrousMacaw), typeof(TimewarpedSergeant)));

        Assert.Equal(["BGS_078 4/6", "BG37_Giant_820 8/5", "X 1/13"], Board(result.Ours));
    }

    [Theory]
    [InlineData(0, 0, 2)]
    [InlineData(77, 0, 0)]
    [InlineData(77, 1, 1)]
    public void Rot_uses_left_this_turn_come_from_its_capture(int entityId, int left, int oozes)
    {
        // A captured Rot (an entity id) brings the uses its turn left (NUM_1), 0 included; without capture data it has 2.
        var rot = Card("BG37_Giant_524", 5, 6, Tribe.Aberration, false) with { EntityId = entityId, ScriptData1 = left };
        var result = Fight(Side(Minion(1, 50, cardId: "TEST_RALLY_SPELL_RIGHT"), rot), Side(Minion(0, 1000, cardId: "W")), oursFirst: true,
                           Only(typeof(TimewarpedRot), typeof(RallySpellOnRight)));

        Assert.Equal(oozes, Count(result, "we get BG36_305"));
    }

    [Theory]
    [InlineData(0, 0, 3)]
    [InlineData(77, 0, 0)]
    [InlineData(77, 1, 1)]
    public void Endurer_uses_left_this_turn_come_from_its_capture(int entityId, int left, int resilient)
    {
        // Five Blood Gems in one Rally: as many become Resilient as the Endurer has uses left (3 without capture data).
        var endurer = Card("BG37_Giant_811", 5, 9, Tribe.Quilboar, false) with { EntityId = entityId, ScriptData1 = left };
        var ours = Side(Minion(1, 50, cardId: "TEST_RALLY_GEM"), Minion(0, 10, cardId: "A"), Minion(0, 10, cardId: "B"), Minion(0, 10, cardId: "C"),
                        Minion(0, 10, cardId: "D"), endurer);
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedEndurer), typeof(RallyGemOthers)));

        Assert.Equal(resilient, result.Ours.Count(m => m.Resilient));
    }

    [Fact]
    public void Cage_gnawer_casts_nothing_when_a_minion_that_is_not_a_beast_attacks()
    {
        var ours = Side(Minion(1, 10, cardId: "M", tribes: Tribe.Mech), Card("BG37_Giant_303", 4, 12, Tribe.Beast, false));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedCageGnawer)));

        Assert.Empty(result.Lines("we cast "));
        Assert.Equal(["M 1/10", "BG37_Giant_303 4/12"], Board(result.Ours));
    }

    [Fact]
    public void Rot_gets_nothing_for_a_spell_on_another_minion()
    {
        // The caster's spell goes to T, right of it; the Rot further right gets nothing.
        var ours = Side(Minion(1, 50, cardId: "TEST_RALLY_SPELL_RIGHT"), Minion(0, 10, cardId: "T"), Card("BG37_Giant_524", 5, 6, Tribe.Aberration, false));
        var result = Fight(ours, Side(Minion(0, 1000, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedRot), typeof(RallySpellOnRight)));

        Assert.Empty(result.Lines("we get "));
    }

    [Fact]
    public void A_beast_summoned_after_the_blessing_gets_it_and_the_bonus_made_before_the_fight_once()
    {
        // The player's "Your Beasts have +4/+3 this game" (BG34_Giant_362pe) was made before the fight: the captured Beast B
        // shows it already. Timewarped Goldrinn dies (taunt, pick 0) and casts Goldrinn's Blessing twice: B +2/+2 → 3/12, not
        // +4/+3 again. Then K2 kills the Taunt T, whose deathrattle summons a 1/1 Beast: it gets the bonus made before the
        // fight and the two casts, 1+4+2 / 1+3+2 = 7/6.
        var ours = Side(Card("BG34_Giant_362", 6, 6, Tribe.Beast, false, CardMechanic.Deathrattle, Keyword.Taunt),
                        Minion(1, 10, cardId: "B", tribes: Tribe.Beast),
                        Minion(1, 3, Keyword.Taunt, "TEST_DR_A", Tribe.Beast)) with
        {
            PlayerEnchantments = [new SimEnchantment(SimInputs.BeastArmyPlayerEnchantment) { ScriptData1 = 4, ScriptData2 = 3 }],
        };
        var result = Fight(ours, Side(Killer(20, 1), Minion(5, 100, cardId: "K2")), oursFirst: false,
                           Only(typeof(TimewarpedGoldrinn), typeof(DeathrattleSummonToken)));

        Assert.Contains(result.Log, l => l.StartsWith("our B 3/12 attacks", StringComparison.Ordinal));
        Assert.Single(result.Lines("summoned our TEST_DR_A_T 7/6"));
    }

    [Fact]
    public void Timewarped_hardlight_prints_divine_shield_although_its_card_data_does_not_say_so()
    {
        Assert.Equal(Keyword.DivineShield, Traits.PrintedKeywordsMissingFromData("BG37_176"));
        Assert.Equal(Keyword.Resilient, Traits.PrintedKeywordsMissingFromData("BG37_005"));
        Assert.Equal(Keyword.None, Traits.PrintedKeywordsMissingFromData("BG37_181"));
    }

    [Theory]
    [InlineData("BG37_Giant_172")]
    [InlineData("BG37_Giant_300")]
    [InlineData("BG37_Giant_303")]
    [InlineData("BG37_Giant_521")]
    [InlineData("BG37_Giant_528")]
    [InlineData("BG37_Giant_531")]
    [InlineData("BG37_Giant_806")]
    [InlineData("BG37_Giant_811")]
    [InlineData("BG37_Giant_820")]
    [InlineData("BG37_Giant_822")]
    [InlineData("BG37_Giant_823")]
    [InlineData("BG37_Giant_894")]
    [InlineData("BG37_Giant_896")]
    [InlineData("BG37_Giant_900")]
    [InlineData("BG37_176")]
    [InlineData("BG37_181")]
    [InlineData("BG37_515")]
    [InlineData("BG37_516")]
    [InlineData("BG34_Giant_015")]
    [InlineData("BG37_Giant_230")]
    [InlineData("BG37_Giant_302")]
    [InlineData("BG37_Giant_400")]
    [InlineData("BG37_Giant_524")]
    [InlineData("BG37_Giant_535")]
    [InlineData("BG37_Giant_816")]
    [InlineData("BG37_Giant_830")]
    [InlineData("BG34_Giant_376")]
    public void The_patch_37_2_timewarped_minions_are_registered_normal_and_golden(string id)
    {
        Assert.True(EffectRegistry.Default.Implements(id, golden: false));
        Assert.True(EffectRegistry.Default.Implements(id, golden: true));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    public void Deios_makes_friendly_deathrattles_trigger_twice(bool golden, int tokens)
    {
        var ours = Side(Minion(1, 1, cardId: "TEST_DR_A"), Card("BG34_Giant_376", 6, 10, Tribe.None, golden));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(TimewarpedDeios), typeof(DeathrattleSummonToken)));

        Assert.Equal(tokens, Count(result, "summoned our TEST_DR_A_T"));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    public void Deios_makes_a_friendly_rally_trigger_twice(bool golden, int casts)
    {
        // The Rally minion's attack casts a spell: twice with Deios (golden three times). A minion without Rally: once.
        var ours = Side(Minion(1, 50, cardId: "TEST_RALLY_CAST", mechanics: CardMechanic.Rally), Card("BG34_Giant_376", 6, 10, Tribe.None, golden));
        var result = Fight(ours, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedDeios), typeof(RallyCast)));
        Assert.Equal(casts, Count(result, "we cast TEST_SPELL"));

        var plain = Side(Minion(1, 50, cardId: "TEST_RALLY_CAST"), Card("BG34_Giant_376", 6, 10, Tribe.None, golden));
        Assert.Single(Fight(plain, Side(Minion(0, 1, cardId: "W")), oursFirst: true, Only(typeof(TimewarpedDeios), typeof(RallyCast))).Lines("we cast TEST_SPELL"));
    }

    [Theory]
    [InlineData(false, "TEST_BC_GROW 5/14", "BG34_Giant_376 6/10")]
    [InlineData(true, "TEST_BC_GROW 10/19", "BG34_Giant_376(G) 12/20")]
    public void Deios_doubles_both_the_rylak_deathrattle_and_the_battlecries_it_triggers(bool golden, string grow, string deios)
    {
        // The Rylak's deathrattle runs twice (golden three times) and each run triggers the left neighbour's Battlecry twice
        // (three times): +4/+4 (golden +9/+9). The right neighbour, Deios, has no Battlecry.
        var ours = Side(Minion(1, 10, cardId: "TEST_BC_GROW"), Card("BG37_Giant_300", 6, 4, Tribe.Beast, false, CardMechanic.Deathrattle, Keyword.Taunt),
                        Card("BG34_Giant_376", 6, 10, Tribe.None, golden));
        var result = Fight(ours, Side(Killer(20, 1), Wall), oursFirst: false, Only(typeof(TimewarpedDeios), typeof(TimewarpedRylak), typeof(BattlecryGrow)));

        Assert.Equal([grow, deios], Board(result.Ours));
    }

    [Fact]
    public void Timewarped_prismscale_acts_only_at_the_end_of_the_turn_now()
    {
        Assert.Null(EffectRegistry.Default.Get("BG34_PreMadeChamp_022", golden: false));
    }
}
