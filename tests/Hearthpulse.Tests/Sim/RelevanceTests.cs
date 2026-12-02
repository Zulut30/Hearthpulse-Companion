using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Tests.Sim;

/// <summary>The "not simulated" flag: generated card table, fallback heuristic and the effect registry.</summary>
public sealed class RelevanceTests
{
    [Fact]
    public void Table_holds_the_hand_labelled_pool()
    {
        var pool = CombatRelevance.Table.Where(r => r.Origin == Origin.Pool).ToList();
        // 302 of the research files of patch 37.0.0.255130 and the pool additions of tools/effects/relevance_additions.json
        // (Murcules, Bassgill, Rot Hide Gnoll: back in the pool of 37.0.2). Fishbait, Tide Oracle Morgl and Water Droplet
        // are additions too, but Origin.Token: the data API has them out of the Tavern pool (seen on boards). Very Hungry
        // Winterfinner and Tarecgosa were relabelled Relevant on 2026-11-19 (real fights: hand buff, golden doubles gains).
        // Patch 37.2 (2026-12-02): 107 new and returning pool minions labelled by hand (R10 of the task card), 36 Relevant.
        Assert.Equal(412, pool.Count);
        Assert.Equal(106, pool.Count(r => r.Relevance == Relevance.Relevant));
        Assert.Equal(Origin.Token, CombatRelevance.Find("BG36_205")?.Origin);
        Assert.Equal(Relevance.Relevant, CombatRelevance.Find("BG27_023_G")?.Relevance);
        Assert.Equal(Relevance.Relevant, CombatRelevance.Find("BG26_350")?.Relevance);
        Assert.Equal(Relevance.Relevant, CombatRelevance.Find("BG25_013_G")?.Relevance);
        Assert.All(pool, r => Assert.NotEqual(string.Empty, r.GoldenCardId));
        Assert.Equal("37.2.0.258741", CombatRelevance.Patch);
    }

    [Theory]
    [InlineData("BG37_042", Relevance.Relevant, "MISSION_DEATHS")] // Crypt Crawler [бой]
    [InlineData("BG37_887_G", Relevance.Relevant, "BONUS_KEYWORD_TRIGGER")] // golden Driftaway Djinni [бой]
    [InlineData("BG37_018", Relevance.Relevant, "SOC_PERSISTENT")] // Prototype Builder: once you have space each combat
    [InlineData("BG37_006", Relevance.None, "ATTACKED_TAVERN")] // Nonchalant Napper [рука]
    [InlineData("BG37_863", Relevance.None, "MISSION_TAVERN")] // Greymist Infiltrator [рука]
    [InlineData("BG37_005", Relevance.Keywords, "KEYWORDS")] // Hardy Felhound: Resilient only
    [InlineData("BG37_325", Relevance.None, "BATTLECRY")] // Young Mukla: out of scope
    [InlineData("BG22_402", Relevance.Resolved, "SOC")] // Mantid Queen: back in the pool, Start of Combat
    [InlineData("BG37_Giant_811", Relevance.Relevant, "BLOOD_GEM_KEYWORD")] // Timewarped Endurer: hand label over the heuristic
    [InlineData("BG37_Giant_302", Relevance.None, "DR_TAVERN")] // Timewarped Cub [рука]
    [InlineData("BGFYM_009", Relevance.Relevant, "TOKEN")] // N'Zoth, the season's Deity
    public void Patch_37_2_cards_carry_their_hand_labels(string cardId, Relevance relevance, string category)
    {
        var row = CombatRelevance.Find(cardId);
        Assert.NotNull(row);
        Assert.Equal((relevance, category), (row.Relevance, row.Category));
    }

    [Theory]
    [InlineData("BG31_803_G", "BG31_803", true)] // Buzzing Vermin
    [InlineData("TB_BaconUps_057", "BGS_008", true)] // Ghastcoiler
    [InlineData("BG_BOT_312t", "BG_BOT_312t", false)] // Microbot token
    [InlineData("TB_BaconUps_032t", "BG_BOT_312t", true)] // golden Microbot
    [InlineData("NOT_A_CARD", "NOT_A_CARD", false)]
    public void Golden_ids_map_to_normal_ids(string cardId, string normal, bool golden) =>
        Assert.Equal((normal, golden), CombatRelevance.Normalize(cardId));

    [Theory]
    [InlineData("BG36_854", false)] // Rescue Bot: deathrattle gives a card (flagged before)
    [InlineData("BG26_146", false)] // Lullabot: end of turn (TRIGGER_VISUAL-style false alarm)
    [InlineData("BG25_001", false)] // Risen Rider: keywords only
    [InlineData("BG24_500", false)] // Amber Guardian: start of combat, resolved at capture
    [InlineData("BG36_207", true)] // Wolf Pup: Rally (missed before)
    [InlineData("BG26_817", true)] // Blade Collector: cleave, no mechanic tag (missed before)
    [InlineData("BG25_354_G", true)] // golden Titus Rivendare
    [InlineData("BG19_010", true)] // Sewer Rat token: deathrattle
    public void Table_decides_known_cards(string cardId, bool relevant) =>
        Assert.Equal(relevant, CombatRelevance.IsCombatRelevant(cardId, card: null, "enUS"));

    [Theory]
    [InlineData("[x]<b>Deathrattle:</b> Summon two\n1/1 Skeletons.", true)]
    [InlineData("<b>Rally:</b> Give your minions +1/+1.", true)]
    [InlineData("After a friendly Beast attacks, gain +2/+2.", true)]
    [InlineData("<b>Avenge (3):</b> Summon a 3/3 Golem.", true)]
    [InlineData("Whenever this takes damage, give your Undead +1 Attack.", true)]
    [InlineData("Has +1 Attack for each friendly minion that died this combat.", true)]
    [InlineData("<b>Rally:</b> Trigger your right-most <b>Battlecry</b>.", true)]
    [InlineData("<b>Battlecry:</b> Gain +2/+2.", false)]
    [InlineData("<b>Deathrattle:</b> Get a Blood Gem.", false)]
    [InlineData("At the end of your turn, give adjacent minions +1 Attack.", false)]
    [InlineData("<b>Rally:</b> Get a random Bounty.", false)]
    [InlineData("Once you have space each combat, summon an Ancestral Automaton.", true)]
    [InlineData("Whenever a friendly minion gains a <b>Bonus Keyword</b>, gain +3/+4.", true)]
    [InlineData("<b>Mission:</b> Once 18 friendly minions die, your Undead have +10 Attack this game. <i>(18 left!)</i>", true)]
    [InlineData("<b>Mission:</b> Once this takes 20 damage, get a Big Brann Play. <i>(20 left!)</i>", true)]
    [InlineData("<b>Mission:</b> Once 5 friendly minions lose <b>Divine Shield</b>, get two random Magnetic Mechs. <i>(5 left!)</i>", true)]
    [InlineData("<b>Mission:</b> Once 8 spells are cast on this, your Blood Gems give an extra +2/+3 this game. <i>(8 left!)</i>", true)]
    [InlineData("<b>Mission:</b> Once this deals 60 damage, get a random Tier 7 minion. <i>(60 left!)</i>", true)]
    [InlineData("<b>Mission:</b> Buy 5 cards to <b>Discover</b> a Tier 4 minion. <i>(5 left!)</i>", false)]
    [InlineData("<b>Mission:</b> Once this minion survives combat, get a Triple Reward.", false)]
    public void Unknown_english_cards_use_the_text_heuristic(string text, bool relevant)
    {
        var card = new Card { Id = "BG99_NEW", Text = text, Mechanics = ["DEATHRATTLE"] };
        Assert.Equal(relevant, CombatRelevance.IsCombatRelevant(card.Id, card, "enUS"));
    }

    [Fact]
    public void Unknown_cards_in_other_languages_fall_back_to_mechanics()
    {
        var rally = new Card { Id = "BG99_RALLY", Text = "<b>Adunata:</b> ottiene +2 Attacco.", Mechanics = ["BACON_RALLY"] };
        var battlecry = new Card { Id = "BG99_CRY", Text = "<b>Grido di battaglia:</b> ottiene +1/+1.", Mechanics = ["BATTLECRY"] };
        Assert.True(CombatRelevance.IsCombatRelevant(rally.Id, rally, "itIT"));
        Assert.False(CombatRelevance.IsCombatRelevant(battlecry.Id, battlecry, "itIT"));
    }

    [Fact]
    public void Not_simulated_means_relevant_without_an_effect()
    {
        var effects = EffectRegistry.FromTypes(typeof(FakeWolfPup), typeof(FakeGrantedDeathrattle), typeof(FakeHandMinion));
        Assert.True(CombatRelevance.IsUnsimulated("BG36_210", false, true, false, [], false, effects)); // no effect registered
        Assert.False(CombatRelevance.IsUnsimulated("BG36_207", false, true, false, [], false, effects)); // Wolf Pup implemented
        Assert.False(CombatRelevance.IsUnsimulated("BG36_207", true, true, false, [], true, effects)); // golden too
        Assert.False(CombatRelevance.IsUnsimulated("BG36_854", false, false, false, [], false, effects)); // tavern-only
        // A deathrattle granted by an enchantment counts unless the enchantment's effect is registered.
        Assert.True(CombatRelevance.IsUnsimulated("BG32_236", false, false, true, ["BG_OTHER_e"], false, effects));
        Assert.False(CombatRelevance.IsUnsimulated("BG32_236", false, false, true, ["BG_TEST_DR_e"], false, effects));
        // Effects that need a hand are simulated for the local player only.
        Assert.False(CombatRelevance.IsUnsimulated("BG34_140", false, true, false, [], false, effects));
        Assert.True(CombatRelevance.IsUnsimulated("BG34_140", false, true, false, [], true, effects));
    }

    [Fact]
    public void Registry_maps_golden_ids_and_reports_duplicates()
    {
        var effects = EffectRegistry.FromTypes(typeof(FakeWolfPup), typeof(GoldenVerminOnly), typeof(NormalVerminOnly), typeof(DuplicateWolfPup));
        Assert.IsType<GoldenVerminOnly>(effects.Get("BG31_803", golden: true));
        Assert.IsType<GoldenVerminOnly>(effects.Get("BG31_803_G", golden: false)); // a golden id implies golden
        Assert.IsType<NormalVerminOnly>(effects.Get("BG31_803", golden: false));
        Assert.Single(effects.Problems, p => p.Contains("BG36_207", StringComparison.Ordinal) && p.Contains("normal", StringComparison.Ordinal));
        Assert.Null(effects.Get("BG36_210", golden: false));
    }

    [Fact]
    public void Built_in_effects_register_cleanly()
    {
        // No card registered twice, no [CardEffect] on a class that is not a creatable CombatEffect.
        Assert.Empty(EffectRegistry.Default.Problems);
    }

    [CardEffect("BG36_207")]
    private sealed class FakeWolfPup : CombatEffect
    {
        public override void OnAttack(Fight fight, Unit self, Unit target)
        {
        }
    }

    [CardEffect("BG36_207")]
    private sealed class DuplicateWolfPup : CombatEffect
    {
    }

    [CardEffect("BG_TEST_DR_e")]
    private sealed class FakeGrantedDeathrattle : CombatEffect
    {
        public override void Deathrattle(Fight fight, Unit self)
        {
        }
    }

    [CardEffect("BG34_140")]
    private sealed class FakeHandMinion : CombatEffect
    {
        public override bool NeedsHand => true;
    }

    [CardEffect("BG31_803_G")]
    private sealed class GoldenVerminOnly : CombatEffect
    {
    }

    [CardEffect("BG31_803", Golden = GoldenFilter.NormalOnly)]
    private sealed class NormalVerminOnly : CombatEffect
    {
    }
}
