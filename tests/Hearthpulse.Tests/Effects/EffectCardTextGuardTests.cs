using System.Reflection;
using System.Text.Json;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Timewarped;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// Guard against stale numbers in the combat effects. Battlegrounds balance changes on the server without a new client
/// build (Ship Master Eudora +6/+6 → +8/+8, Stalwart Kodo ×1 → ×2, The Last One Standing +15 → +10 and "improve this"
/// came that way), so each number an effect uses (its printed fallback when the minion carries no script data) is listed
/// here as the card text it comes from, and the test checks that text against the latest card data in the fixture
/// <c>Fixtures/Effects/effect-card-texts.json</c>. After a balance patch: regenerate the fixture with
/// <c>python3 -I tools/effects/gen_effect_texts.py &lt;cards.json&gt;</c> (HearthstoneJSON latest enUS), run this test, fix the
/// effects it names and their rows. Offline and deterministic: the test never reads the network.
/// <para>
/// When parallel packages update the effects for one patch (TASK-2026-12-02, patch 37.2), the fixture is regenerated once
/// and each package keeps its rows in its own partial file (<c>EffectCardTextGuardTests.&lt;Package&gt;.cs</c>): new rows in
/// <c>…Rows()</c>, the ids still stale on the new fixture in <c>…Pending()</c>. A pending id is skipped by the comparisons
/// until its package fixes the effect and the row, then removed from the list (a pending id that matches fails).
/// </para>
/// </summary>
public sealed partial class EffectCardTextGuardTests
{
    /// <summary>
    /// The card text each effect in Effects/attack, deaths, ongoing, spells, timewarped, rewards, anomalies, player,
    /// quests and secrets implements, with the numbers its code uses: the normal card and the golden card (hero powers and trinkets have
    /// none). Every registered card id of those folders has a row here or in a package's partial file (a new effect adds one).
    /// </summary>
    private static readonly (string Id, string Normal, string? Golden)[] BaseRows =
    [
        // attack/
        ("BG20_104", "Rally: This plays a Blood Gem on all your other minions.", "Rally: This plays 2 Blood Gems on all your other minions."),
        ("BG25_016", "Rally: Remove all Bonus Keywords from the target.", "Rally: Remove all Bonus Keywords from the target."),
        ("BG26_817", "Also damages the enemies next to whomever this attacks.", "Also damages the enemies next to whomever this attacks."),
        ("BG27_017", "Deal damage equal to this minion's Attack to the target and an adjacent minion.", "Deal damage equal to this minion's Attack to the target and its neighbors."),
        ("BG29_816", "Whenever another friendly Dragon attacks, give it +3/+1.", "Whenever another friendly Dragon attacks, give it +6/+2."),
        ("BG29_888", "Rally: Gain +2 Attack.", "Rally: Gain +4 Attack."),
        ("BG33_318", "Rally: Give another friendly Murloc Venomous.", "Rally: Give 2 other friendly Murlocs Venomous."),
        ("BG33_430", "Whenever another friendly minion attacks, this plays a Blood Gem on it.", "Whenever another friendly minion attacks, this plays 2 Blood Gems on it."),
        ("BG33_883", "Rally: This plays 4 permanent Blood Gems on itself.", "Rally: This plays 8 permanent Blood Gems on itself."),
        ("BG33_886", "Rally: This plays a Blood Gem on itself.", "Rally: This plays 2 Blood Gems on itself."),
        ("BG34_140", "Attack Murloc from your hand for this combat only.", "Rally: Summon the 2 highest-Attack Murlocs from your hand for this combat only."),
        ("BG34_320", "Rally: Give a friendly minion of each type +10/+10 permanently and improve this.", "Rally: Give a friendly minion of each type +10/+10 permanently and improve this, twice."),
        ("BG34_604", "Rally: Gain the target's Attack.", "Rally: Gain double the target's Attack."),
        ("BG36_102", "After this attacks, deal damage equal to this minion's Attack to the highest- Health enemy minion.", "deal damage equal to double this minion's Attack to the highest- Health enemy minion."),
        ("BG36_200", "Rally: Summon a 1/1 Beast.", "Rally: Summon two 1/1 Beasts."),
        ("BG36_207", "Rally: Give your other minions +4/+1.", "Rally: Give your other minions +8/+2."),
        ("BG36_208", "After a friendly Rally minion attacks, trigger your left-most Deathrattle.", "After a friendly Rally minion attacks, trigger your left-most Deathrattle twice."),
        ("BG36_210", "Rally: Summon a Tasty Lobster.", "Rally: Summon a Golden Tasty Lobster."),
        ("BG36_211", "Whenever a friendly Beast attacks, give your Beasts +2/+1.", "Whenever a friendly Beast attacks, give your Beasts +4/+2."),
        ("BG36_241", "Rally: Cast Mighty Dragonbreath.", "Rally: Cast Mighty Dragonbreath twice."),
        ("BG36_246", "Give your minions +3/+2. Repeat for your Dragons. Repeat for your minions with Divine Shield.", null),
        ("BG36_333", "Rally: Summon a Golem with this minion's stats to attack the target first.", "Rally: Summon a Golem with double this minion's stats to attack the target first."),
        ("BG36_849", "Rally: Gain Divine Shield.", "Rally: Gain Divine Shield."),
        ("BG20_GEM", "Give a minion +1/+1.", null),
        ("BGS_126", "After this attacks and kills a minion, deal excess damage to an adjacent enemy.", "After this attacks and kills a minion, deal excess damage to both adjacent enemies."),
        ("BG33_885", "Rally: Your Blood Gems give an extra +1/+1 this game.", "Rally: Your Blood Gems give an extra +2/+2 this game."),
        ("BG27_513", "When this attacks and kills a minion, give its maximum stats to a minion in your hand.", "When this attacks and kills a minion, give double its maximum stats to a minion in your hand."),
        ("BG34_Giant_041", "Rally: Trigger your right-most Battlecry and Deathrattle.", "Rally: Trigger your right-most Battlecry and Deathrattle twice."),

        // deaths/
        ("BG19_010", "Deathrattle: Summon a 2/3 Turtle with Taunt.", "Deathrattle: Summon a 4/6 Turtle with Taunt."),
        ("BG23_318", "Deathrattle: Destroy the minion that killed this.", "Deathrattle: Destroy the minion that killed this."),
        ("BG25_010", "Deathrattle: Summon a 2/1 Hand with Reborn.", "Deathrattle: Summon two 2/1 Hands with Reborn."),
        ("BG25_022", "Deathrattle: Give a friendly Undead +1/+2.", "Deathrattle: Give a friendly Undead +2/+4."),
        ("BG25_354", "Your Deathrattles trigger an extra time.", "Your Deathrattles trigger 2 extra times."),
        ("BG26_350", "Deathrattle: Summon the highest-Health Murloc from your hand for this combat only.", "Deathrattle: Summon the 2 highest-Health Murlocs from your hand for this combat only."),
        ("BG28_300", "Deathrattle: Summon two 1/1 Skeletons.", "Deathrattle: Summon four 1/1 Skeletons."),
        ("BG28_309", "Deathrattle: Give a different friendly Undead Reborn.", "Deathrattle: Give 2 different friendly Undead Reborn."),
        ("BG29_611", "Deathrattle: Summon a 1/1 Microbot.", "Deathrattle: Summon a 2/2 Microbot."),
        ("BG30_125", "Deathrattle: Summon three 1/1 Skeletons.", "Deathrattle: Summon six 1/1 Skeletons."),
        ("BG31_801", "Deathrattle: Summon a 2/2 Beetle.", "Deathrattle: Summon two 2/2 Beetles."),
        ("BG31_803", "Deathrattle: Summon a 2/2 Beetle.", "Deathrattle: Summon two 2/2 Beetles."),
        ("BG31_809", "Deathrattle: Your Beetles have +5/+5 this game. Summon a 2/2 Beetle.", "Deathrattle: Your Beetles have +10/+10 this game. Summon two 2/2 Beetles."),
        ("BG31_925", "Deathrattle: Give all your Naga +2/+1.", "Deathrattle: Give all your Naga +4/+2."),
        ("BG31_999", "Destroy the minion to the left. Deathrattle: Summon an exact copy of it.", "Destroy adjacent minions. Deathrattle: Summon exact copies of them."),
        ("BG33_828", "Deathrattle: Give your minions +8/+8.", "Deathrattle: Give your minions +8/+8 twice."),
        ("BG34_690", "Deathrattle: Your Undead have +2 Attack this game", "Deathrattle: Your Undead have +4 Attack this game"),
        ("BG35_604", "Deathrattle: Summon two Sewer Rats that summon 2/3 Turtles with Taunt.", "Deathrattle: Summon two Golden Sewer Rats that summon 4/6 Turtles with Taunt."),
        ("BG36_202", "Deathrattle: Give a random friendly Beast +2/+1.", "Deathrattle: Give a random friendly Beast +4/+2."),
        ("BG36_209", "After a friendly minion attacks, your Beetles have +4/+4 this game. Deathrattle: Summon a 2/2 Beetle.", "After a friendly minion attacks, your Beetles have +8/+8 this game. Deathrattle: Summon two 2/2 Beetles."),
        ("BG36_116", "Deathrattle: Summon a 1/1 Tentacle. Give your minions +1 Attack.", "Deathrattle: Summon two 1/1 Tentacles. Give your minions +2 Attack."),
        ("BG36_MidGameEffect_000t12e", "Reborn. Is Reborn with full stats and Bonus Keywords.", null),
        ("BG36_MidGameEffect_000t2e2", "Deathrattle: Give this minion's max Health to another friendly minion.", null),
        ("BG36_MidGameEffect_000te2", "Deathrattle: Give this minion's Attack to another friendly minion.", null),
        ("BG_BOT_606", "Deathrattle: Deal 4 damage to a random enemy minion.", "Deathrattle: Deal 4 damage to a random enemy minion, twice."),
        ("BG21_006", "Deathrattle: Give this minion's maximum Health to another friendly minion.", "Deathrattle: Give this minion's maximum Health to another friendly minion, twice."),
        ("BGS_008", "Deathrattle: Summon 2 random Deathrattle minions.", "Deathrattle: Summon 4 random Deathrattle minions."),
        ("BGS_018", "Deathrattle: Your Beasts have +5/+5 this game", "Deathrattle: Your Beasts have +10/+10 this game"),
        ("BGS_040", "Deathrattle: Give 3 friendly Dragons Divine Shield.", "Deathrattle: Give 6 friendly Dragons Divine Shield."),
        ("BG23_017", "Battlecry and Deathrattle: Your Blood Gems give an extra +1/+1 this game.", "Battlecry and Deathrattle: Your Blood Gems give an extra +2/+2 this game."),
        ("BG36_205", "This can't gain stats. Deathrattle: Give the minion that killed this +5/+5.", "This can't gain stats. Deathrattle: Give the minion that killed this +10/+10."),

        // ongoing/
        ("BG25_008", "Has +4/+2 for each friendly Eternal Knight that died this game", "Has +8/+4 for each friendly Eternal Knight that died this game"),
        ("BG25_009", "Deathrattle: Summon 1 Eternal Knight.", "Deathrattle: Summon a Golden Eternal Knight."),
        ("BG26_802", "After you summon a Beast in combat, double its Attack.", "After you summon a Beast in combat, triple its Attack."),
        ("BG26_805", "For the rest of this combat, your Beasts have +1 Attack.", "For the rest of this combat, your Beasts have +2 Attack."),
        ("BG27_023", "Whenever this kills a minion, give a minion in your hand +3/+3.", "Whenever this kills a minion, give a minion in your hand +6/+6."),
        ("BG29_300", "Whenever this takes damage, give a minion in your hand +2/+1.", "Whenever this takes damage, give a minion in your hand +4/+2."),
        ("BG21_015", "This permanently keeps Bonus Keywords and stats gained in combat.", "This permanently keeps Bonus Keywords and double stats gained in combat."),
        ("BG27_556", "Once you have space each combat, summon the highest- Attack Murloc from your hand for this combat only.", "Once you have space each combat, summon the 2 highest- Attack Murlocs from your hand for this combat only."),
        ("BG31_835", "Avenge (4): Get a random Undead. Deathrattle: Summon it from your hand for this combat only.", "Avenge (4): Get 2 random Undead. Deathrattle: Summon them from your hand for this combat only."),
        ("BG33_155", "After another friendly Demon deals damage, gain +2/+2 permanently.", "After another friendly Demon deals damage, gain +4/+4 permanently."),
        ("BG34_322", "give it double this minion's maximum stats. (3 times per combat.)", "give it triple this minion's maximum stats. (3 times per combat.)"),
        ("BG34_403", "Avenge (5): Summon an Eternal Knight. It attacks immediately.", "Avenge (5): Summon a Golden Eternal Knight. It attacks immediately."),
        ("BG34_405", "Has Taunt while this has Divine Shield. Avenge (3): Gain Divine Shield.", "Has Taunt while this has Divine Shield. Avenge (3): Gain Divine Shield."),
        ("BG35_342", "Has +4/+2 for each Deathrattle you've triggered this game", "Has +8/+4 for each Deathrattle you've triggered this game"),
        ("BG35_602", "Whenever you summon a Beast, give it +2 Attack and improve this permanently.", "Whenever you summon a Beast, give it +4 Attack and improve this permanently."),
        ("BG35_814", "Mission: Once this reaches 6 Attack, gain Divine Shield permanently.", "Mission: Once this reaches 6 Attack, gain Divine Shield permanently."),
        ("BG36_113", "Deathrattle: Give your Deity +2/+1.", "Deathrattle: Give your Deity +4/+2."),
        ("BG36_318", "Deathrattle: Give your Deity +2/+1.", "Deathrattle: Give your Deity +4/+2."),
        ("BG36_360t4", "This minion's Divine Shield takes 3 hits to break.", "This minion's Divine Shield takes 4 hits to break."),
        ("BG36_360_Gt4", "This minion's Divine Shield takes 4 hits to break.", null),
        ("BG36_360t9", "Deathrattle: Summon a Golem with this minion's stats.", "Deathrattle: Summon a Golem with double this minion's stats."),
        ("BG36_360_Gt9", "Deathrattle: Summon a Golem with double this minion's stats.", null),
        ("BG36_514", "After a friendly minion is Reborn, gain Divine Shield and +8/+8.", "After a friendly minion is Reborn, gain Divine Shield and +16/+16."),
        ("BG36_515", "After a friendly minion is Reborn, give stats equal to its Attack to your right-most Undead.", "After a friendly minion is Reborn, give stats equal to double its Attack to your right-most Undead."),
        ("BG36_MidGameEffect_000t15e", "This minion's Divine Shield takes 3 hits to break.", null),
        ("BG36_MidGameEffect_000t60e", "Immune while attacking.", null),
        ("BG36_MidGameEffect_000t61e", "Deathrattle: Summon a Golem with this minion's stats.", null),
        ("BGDUO31_208", "Has +4/+4 for each of your team's San'layn Scribes that died this game", "Has +8/+8 for each of your team's San'layn Scribes that died this game"),
        ("BGDUO_701", "Battlecry, Deathrattle, and Rally: Give your team's Deities +4/+4.", "Battlecry, Deathrattle, and Rally: Give your team's Deities +8/+8."),
        ("BGFYM_000", "After this awakens, give this minion's stats split amongst your other minions.", "After this awakens, give double this minion's stats split amongst your other minions."),
        ("BGFYM_011", "Deity (4). Deathrattle: Summon your first 2 Aberrations that died this combat with their max stats (except Deities).", "Deity (4). Deathrattle: Summon your first 4 Aberrations that died this combat with their max stats (except Deities)."),
        ("BG35_883", "Your spells that target friendly minions cast twice.", "Your spells that target friendly minions cast three times."),
        ("BG_LOE_077", "Your Battlecries trigger twice.", "Your Battlecries trigger three times."),
        ("BGS_041", "After you trigger a Battlecry, give your Dragons +2/+2.", "After you trigger a Battlecry, give your Dragons +4/+4."),
        ("TB_BaconShop_HERO_33_Buddy", "Whenever your Amalgam gains stats, this gains them too.", "Whenever your Amalgam gains stats, this gains them twice."),
        ("BG25_013", "Has +1 Attack for each friendly minion that died this combat.", "Has +2 Attack for each friendly minion that died this combat."),
        ("BG36_110", "Battlecry: Give your Deity +2/+1.", "Battlecry: Give your Deity +4/+2."),
        ("BG31_148", "Battlecry: Give your other minions +3/+2. Repeat for each different Bonus Keyword in your warband.",
         "Battlecry: Give your other minions +6/+4. Repeat for each different Bonus Keyword in your warband."),
        ("BG25_011", "Battlecry: Your Undead have +1 Attack this game", "Battlecry: Your Undead have +2 Attack this game"),
        ("BG26_963", "Battlecry and Start of Combat: Give your other Dragons +1/+1.", "Battlecry and Start of Combat: Give your other Dragons +2/+2."),
        ("BG36_360", "This has a different Dark Gift, stats, and Tier each game!", "This has a different Dark Gift, stats, and Tier each game!"),
        ("BG36_360t6", "Has +4/+4 for each Battlecry you've triggered this game", "Has +8/+8 for each Battlecry you've triggered this game"),
        ("BG36_360_Gt6", "Has +8/+8 for each Battlecry you've triggered this game", null),
        ("BG31_149", "Battlecry: Gain a random Bonus Keyword.", "Battlecry: Gain 2 random Bonus Keywords."),
        ("BG25_034", "Battlecry: Make a friendly minion from Tier 6 or below Golden.", "Battlecry: Make two friendly minions from Tier 6 or below Golden."),
        ("BG32_231", "Battlecry: Make a friendly Pirate from Tier 4 or below Golden.", "Battlecry: Make 2 friendly Pirates from Tier 4 or below Golden."),
        ("BG28_303", "Battlecry: Destroy a friendly Undead to get a plain copy of it.", "Battlecry: Destroy a friendly Undead to get 2 plain copies of it."),
        ("BG32_340", "Battlecry: Destroy a friendly Undead to Discover an Undead.", "Battlecry: Destroy a friendly Undead to Discover 2 Undead."),

        // spells/ (and the Tavern spells cast in combat)
        ("BG35_921", "Has +2/+1 for each Tavern spell you've cast this game.", "Has +4/+2 for each Tavern spell you've cast this game."),
        ("BG32_111", "Battlecry and Deathrattle: Get a Misplaced Tea Set.", "Battlecry and Deathrattle: Get 2 Misplaced Tea Sets."),
        ("BG32_336", "Battlecry and Deathrattle: Get a Seafood Stew.", "Battlecry and Deathrattle: Get 2 Seafood Stews."),
        ("BG32_820", "Battlecry and Deathrattle: Get a Shiny Ring.", "Battlecry and Deathrattle: Get 2 Shiny Rings."),
        ("BG33_821", "Battlecry and Deathrattle: Get a random Bounty.", "Battlecry and Deathrattle: Get 2 random Bounties."),
        ("BG34_171", "Deathrattle: Get a random Magnetic Volumizer.", "Deathrattle: Get 2 random Magnetic Volumizers."),
        ("BG34_633", "Battlecry and Deathrattle: Get a random Chromadrake.", "Battlecry and Deathrattle: Get 2 random Chromadrakes."),
        ("BG34_682", "Battlecry and Deathrattle: Get a Blood Gem Barrage.", "Battlecry and Deathrattle: Get 2 Blood Gem Barrages."),
        ("BG35_881", "Battlecry and Deathrattle: Get an Arcane Absorption.", "Battlecry and Deathrattle: Get 2 Arcane Absorptions."),
        ("BG36_101", "Deathrattle: Get a random 1-Cost Tavern spell.", "Deathrattle: Get two random 1-Cost Tavern spells."),
        ("BG36_103", "Battlecry and Deathrattle: Get an Energizing Chamber.", "Battlecry and Deathrattle: Get 2 Energizing Chambers."),
        ("BG36_731", "Deathrattle: Get a Methodical Madness.", "Deathrattle: Get 2 copies of Methodical Madness."),
        ("BG36_854", "Deathrattle: Get a Repair Job.", "Deathrattle: Get 2 Repair Jobs."),
        ("BGDUO_111", "Deathrattle: You and your teammate each get a Blood Gem.", "Deathrattle: You and your teammate each get 2 Blood Gems."),
        ("BG20_101", "Rally: Get a Blood Gem.", "Rally: Get 2 Blood Gems."),
        ("BG33_822", "Rally: Get a random Bounty.", "Rally: Get 2 random Bounties."),
        ("BG36_204", "Rally: Get a random Beast.", "Rally: Get 2 random Beasts."),
        ("BG36_242", "Rally: Get a random Chromadrake.", "Rally: Get 2 random Chromadrakes."),
        ("BG36_331", "Rally: Get a random Choose One card.", "Rally: Get 2 random Choose One cards."),
        ("BG34_319", "Battlecry, Deathrattle, and Rally: Get a random Tier 6 minion.", "Battlecry, Deathrattle, and Rally: Get two random Tier 6 minions."),
        ("BG32_324", "Avenge (4): Get a Butchering.", "Avenge (4): Get 2 Butcherings."),
        ("BG36_848", "Avenge (3): Get a plain copy of a minion that started in your warband this combat.", "Avenge (3): Get 2 plain copies of a minion that started in your warband this combat."),
        ("BG28_741", "Whenever you cast a Tavern spell, give your minions with Divine Shield +4 Attack.", "Whenever you cast a Tavern spell, give your minions with Divine Shield +8 Attack."),
        ("BG36_921", "Whenever you cast a spell on this, gain +1 Health.", "Whenever you cast a spell on this, gain +2 Health."),
        ("BG34_692", "After you cast a Tavern spell, your Undead have +3 Attack this game", "After you cast a Tavern spell, your Undead have +6 Attack this game"),
        ("BG36_640", "Whenever you cast a spell on this, it casts Misplaced Tea Set.", "Whenever you cast a spell on this, it casts Misplaced Tea Set twice."),
        ("BG28_583", "Whenever a Blood Gem is played on this, this plays a Blood Gem on a different friendly minion.", "Whenever a Blood Gem is played on this, this plays 2 Blood Gems on a different friendly minion."),
        ("BG36_853", "Whenever you cast a spell on a Mech, Magnetize a 5/5 Satellite to it.", "Whenever you cast a spell on a Mech, Magnetize a 5/5 Satellite to it twice."),
        ("BG34_925", "Rally: Cast Chef's Choice on the minion to the right.", "Rally: Cast Chef's Choice on the minion to the right twice."),
        ("BG36_111", "Whenever you cast a Tavern spell, give your minions and Deity +3/+3.", "Whenever you cast a Tavern spell, give your minions and Deity +6/+6."),
        ("BG36_704", "Whenever you cast a spell on a Murloc, give Murlocs in your hand and board +3/+4.", "Whenever you cast a spell on a Murloc, give Murlocs in your hand and board +6/+8."),
        ("BG36_MagicItem_211", "After you cast a spell on a friendly minion, this casts it on another friendly minion.", null),
        ("BG36_MagicItem_404", "After you cast a Tavern spell, give your Deity +4/+4.", null),
        ("BG36_MagicItem_404t", "After you cast a Tavern spell, give your Deity +10/+10.", null),
        ("BG35_MagicItem_710", "After you cast a Tavern spell, give your Pirates +4/+4.", null),
        ("BG30_MagicItem_547", "Whenever you cast a Tavern spell, your Undead have +1 Attack this game", null),
        ("BG30_MagicItem_547t", "Whenever you cast a Tavern spell, your Undead have +2 Attack this game", null),
        ("BG32_MagicItem_893", "Whenever you cast a Tavern spell, give the left-most minion in your hand and warband +3/+3.", null),
        ("BG36_MagicItem_820", "After you cast a Tavern spell, give Flighty Scouts in your hand and warband +3/+3.", null),
        ("BG36_109", "Whenever a card is added to your hand, give your Deity +4/+5.", "Whenever a card is added to your hand, give your Deity +8/+10."),
        ("BG27_005", "Whenever you cast a Tavern spell, give your minions +1 Attack.", "Whenever you cast a Tavern spell, give your minions +1 Attack twice."),
        ("BG36_622", "Whenever you cast a spell on a Naga, give your minions +2/+3.", "Whenever you cast a spell on a Naga, give your minions +4/+6."),
        ("BG36_703", "Whenever you cast a spell on this, give the left-most minion in your hand +9/+9.", "Whenever you cast a spell on this, give the left-most minion in your hand +18/+18."),
        ("BG36_108", "Whenever you cast a Tavern spell, give this and your Deity +1/+2.", "Whenever you cast a Tavern spell, give this and your Deity +2/+4."),
        ("BG28_888", "Give a friendly minion of each type +3/+3.", null),
        ("BG28_518", "Get a different minion of the same type.", null),
        ("BG30_MagicItem_434", "Your first spell each turn casts an extra time.", null),
        ("BG36_MagicItem_371", "Your Tavern spells give an extra +1/+1. After you cast a spell on a minion, improve for this turn only.", null),
        ("BG32_MagicItem_808", "After you cast 4 spells, this plays a Blood Gem on all your minions.", null),
        ("BG32_MagicItem_808t", "After you cast 5 spells, this plays two Blood Gems on all your minions.", null),
        ("BG28_603", "Once you have space in combat, summon two 2/2 Beetles and give them Taunt. (2 left!)", null),
        ("BG36_360t5", "Rally: Get a random minion of your most common type.", "Rally: Get 2 random minions of your most common type."),
        ("BG36_521", "Deathrattle: Get a Lockbox. If you already have one, it opens 1 turn sooner instead.", "it opens 2 turns sooner instead."),

        // timewarped/, rewards/, anomalies/ (and Death's Embrace in deaths/)
        ("BG34_Giant_074t", "Discover a Pirate to crew the ship.", "Discover 2 Pirates to crew the ship."),
        ("BG33_Reward_021", "Your Rallies trigger an extra time.", null),
        ("BG36_MidGameEffect_000t29e", "Has +2/+2 for each Deathrattle you've triggered this game.", null),
        ("BG36_MidGameEffect_000t29te", "Has +1/+1 for each Deathrattle you've triggered this game.", null),
        ("BG34_Giant_001", "Battlecry and Deathrattle: Gain 1 Gold next turn.", "Battlecry and Deathrattle: Gain 2 Gold next turn."),
        ("BG34_Giant_017", "Deathrattle: Give a random minion in your hand +7/+7 and summon it for this combat only.", "Deathrattle: Give a random minion in your hand +14/+14 and summon it for this combat only."),
        ("BG34_Giant_069", "Whenever this takes damage, your Blood Gems give an extra +1 Attack this game. (3 times per combat.)", "Whenever this takes damage, your Blood Gems give an extra +2 Attack this game. (3 times per combat.)"),
        ("BG34_Giant_071", "Deathrattle: Summon the highest-Health minion from your hand and give it Divine Shield for this combat only.", "Deathrattle: Summon the 2 highest-Health minions from your hand and give them Divine Shield for this combat only."),
        ("BG34_Giant_081", "Whenever this takes damage, your Undead have +1 Attack this game", "Whenever this takes damage, your Undead have +2 Attack this game"),
        ("BG34_Giant_207", "Whenever this kills a minion, give the left-most minion in your hand +4/+4.", "Whenever this kills a minion, give the left-most minion in your hand +8/+8."),
        ("BG34_Giant_208", "Once per combat, when this attacks and kills a minion, get a Triple Reward.", "Once per combat, when this attacks and kills a minion, get 2 Triple Rewards."),
        ("BG34_Giant_306", "Deathrattle: Your Blood Gems give an extra +2 Health this game.", "Deathrattle: Your Blood Gems give an extra +4 Health this game."),
        ("BG34_Giant_328", "Deathrattle: Summon and get 4 random Pirates.", "Deathrattle: Summon and get 8 random Pirates."),
        ("BG34_Giant_331", "Deathrattle: Trigger an adjacent minion's Deathrattle (except Timewarped Warghoul).", "Deathrattle: Trigger adjacent minions' Deathrattles (except Timewarped Warghoul)."),
        ("BG34_Giant_342", "Start of Combat: Give the Undead to the right Reborn and", "Start of Combat: Give adjacent Undead Reborn"),
        ("BG34_Giant_581", "Whenever a friendly Beast dies, gain +2/+3 permanently.", "Whenever a friendly Beast dies, gain +4/+6 permanently."),
        ("BG34_Giant_595", "After you summon a minion in combat, double its stats.", "After you summon a minion in combat, triple its stats."),
        ("BG34_Giant_608", "Deathrattle: This plays 3 Blood Gems on all your Quilboar.", "Deathrattle: This plays 6 Blood Gems on all your Quilboar."),
        ("BG34_Giant_618", "Deathrattle: Summon five 1/1 Skeletons. Any that don't fit give your Undead +1 Attack this game", "Deathrattle: Summon ten 1/1 Skeletons. Any that don't fit give your Undead +1 Attack this game"),
        ("BG34_Giant_644", "After a friendly minion loses Divine Shield, your Blood Gems give an extra +1 Attack this game.", "After a friendly minion loses Divine Shield, your Blood Gems give an extra +2 Attack this game."),
        ("BG34_Giant_654", "After you summon a minion, give your minions +4 Attack permanently.", "After you summon a minion, give your minions +8 Attack permanently."),
        ("BG34_Giant_674", "Deathrattle: Summon 2 Imps with this minion's maximum stats.", "Deathrattle: Summon 4 Imps with this minion's maximum stats."),
        ("BG34_Giant_679", "Whenever this takes damage, give a friendly minion of each type +2/+1 permanently.", "Whenever this takes damage, give a friendly minion of each type +2/+1 permanently, twice."),
        ("BG34_Giant_680", "Also damages adjacent minions. Rally: If you control another Golden minion, gain Divine Shield.", "Also damages adjacent minions. Rally: If you control another Golden minion, gain Divine Shield."),
        ("BG34_Giant_687", "Battlecry, Deathrattle, and Rally: Your Beetles have +2/+2 this game. Summon a 2/2 Beetle.", "Battlecry, Deathrattle, and Rally: Your Beetles have +4/+4 this game. Summon two 2/2 Beetles."),
        ("BG34_PreMadeChamp_004", "After you summon a Beast, give it +4/+3.", "After you summon a Beast, give it +8/+6."),
        ("BG34_PreMadeChamp_020", "Avenge (1): Give your Dragons +6/+4.", "Avenge (1): Give your Dragons +12/+8."),
        ("BG27_Reward_802", "Your Battlecries trigger an extra time.", null),
        ("BG27_Reward_803", "Your Deathrattles trigger an extra time.", null),
        ("BG28_Reward_501", "Your Tavern spells cast an extra time.", null),
        // E6a: Timewarped minions and rewards out of today's pool.
        ("BG34_Giant_027", "Whenever a friendly minion is attacked, give it +8 Attack permanently.", "Whenever a friendly minion is attacked, give it +16 Attack permanently."),
        ("BG34_Giant_104", "Deathrattle: Give this minion's Blood Gems to 2 different friendly Quilboar.", "Deathrattle: Give this minion's Blood Gems to 2 different friendly Quilboar, twice."),
        ("BG34_Giant_362", "Deathrattle: Cast Goldrinn's Blessing twice.", "Deathrattle: Cast Goldrinn's Blessing four times."),
        ("BG34_Giant_656", "After a friendly minion loses Divine Shield, give your minions +3/+3 permanently.", "After a friendly minion loses Divine Shield, give your minions +6/+6 permanently."),
        ("BG34_Giant_068", "Rally: Give a different friendly minion Divine Shield permanently.", "Rally: Give 2 different friendly minions Divine Shield permanently."),
        ("BG34_Giant_024", "After a friendly minion is Reborn, give your minions +2/+2 permanently.", "After a friendly minion is Reborn, give your minions +4/+4 permanently."),
        ("BG34_PreMadeChamp_056", "After you summon a minion in combat, get a copy of Deep Blues.", "After you summon a minion in combat, get 2 copies of Deep Blues."),
        ("BG34_Giant_031", "Deathrattle: Give a friendly Beast +1/+1 and this Deathrattle.", "Deathrattle: Give a friendly Beast +2/+2 and this Deathrattle."),
        ("BG34_Giant_619", "Deathrattle: Summon and get a minion from a random opponent's warband.", "Deathrattle: Summon and get a minion from a random opponent's warband, twice."),
        ("BG34_Giant_592", "Deathrattle: Give a random friendly minion Windfury, Divine Shield, and Taunt.", "Deathrattle: Give 2 random friendly minions Windfury, Divine Shield, and Taunt."),
        ("BG34_Giant_010", "Deathrattle: Give this minion's maximum stats to another friendly minion.", "Deathrattle: Give this minion's maximum stats to another friendly minion, twice."),
        ("BG34_Treasure_994", "Also damages adjacent minions.", "Also damages adjacent minions."),
        ("BG27_Reward_502", "Avenge (3): Deal 10 damage to the highest-Health enemy minion.", null),
        ("BG24_Reward_113", "After a friendly Deathrattle minion dies, give it +5/+5 permanently.", null),
        ("BG28_Reward_518", "Avenge (7): When you have space, summon a 50/50 Amalgam.", null),
        ("BG24_Reward_125", "Your minions have +4 Attack.", null),
        ("BG28_Reward_505", "Whenever you summon a minion in combat, give it +4/+4. Avenge (4): Improve this permanently.", null),
        ("BG24_Reward_364", "Your minions have +7/+7. After they attack, they die.", null),
        ("BG27_Anomaly_802", "Your Battlecries and Deathrattles trigger an extra time.", null),

        // player/: hero powers and trinkets (no golden version). Text with a number the code uses, or the rule it follows.
        ("TB_BaconShop_HP_107", "Give +1/+2 and Taunt to minions you summon during combat.", null),
        ("BG20_HERO_100p", "After a friendly minion kills an enemy, give it +1 Attack permanently.", null),
        ("BG22_HERO_002p", "summon a copy of your highest-Attack minion. (Unlocks on Turn 7.)", null),
        ("BG22_HERO_003p", "summon a copy of your highest-Health minion. (Unlocks on Turn 7.)", null),
        ("BG22_HERO_305p", "Avenge (4): Summon a 1/1 Whelp that attacks immediately. Improve this by +1/+1.", null),
        ("BG23_HERO_201p", "Once you have space each combat, summon a 2/2 Tentacle with Taunt.", null),
        ("BG25_HERO_103p", "Start of Combat: Destroy it. Once you have space, resummon an exact copy.", null),
        ("BG30_MagicItem_433", "The first time a friendly minion dies each combat, give its maximum stats to a random friendly minion.", null),
        ("BG30_MagicItem_433t", "give its maximum stats to 2 random friendly minions.", null),
        ("BG30_MagicItem_437", "Avenge (5): Give a random friendly Undead Reborn.", null),
        ("BG30_MagicItem_442", "Whenever a friendly Quilboar dies, summon a Golem with stats equal to its Blood Gems.", null),
        ("BG30_MagicItem_540", "After you summon a Beast in combat, double its Attack.", null),
        ("BG30_MagicItem_546", "After a friendly Quilboar attacks each combat, this plays a Blood Gems on all your Quilboar.", null),
        ("BG30_MagicItem_700", "Your first Deathrattle each combat triggers an extra time.", null),
        ("BG30_MagicItem_864", "Avenge (3): Give your minions +4/+5 permanently and deal 1 damage to them.", null),
        ("BG30_MagicItem_880", "Your minions have +2/+1.", null),
        ("BG30_MagicItem_880t", "Your minions have +8/+5.", null),
        ("BG30_MagicItem_886", "Whenever you summon a minion, give it Divine Shield. (5 times per combat.)", null),
        ("BG30_MagicItem_910", "After a friendly Mech loses Divine Shield, give it Divine Shield. (3 times per combat.)", null),
        ("BG30_MagicItem_925", "Whenever a friendly minion attacks, give it +4 Attack.", null),
        ("BG30_MagicItem_978", "After you summon a Mech in combat, give a friendly Mech Divine Shield.", null),
        ("BG32_MagicItem_200", "Whenever a friendly Beast attacks, give it +4 Attack and permanently improve this.", null),
        ("BG32_MagicItem_301", "After you summon a Murloc in combat, give it Divine Shield.", null),
        ("BG32_MagicItem_363", "Whenever a friendly Dragon attacks, give it Divine Shield. (3 times per combat.)", null),
        ("BG32_MagicItem_860", "Avenge (5): Summon a 2/2 Beetle. Give it Taunt.", null),
        ("BG32_MagicItem_860t", "Avenge (8): Summon two 2/2 Beetles. Give them Taunt.", null),
        ("BG32_MagicItem_862", "After you trigger a Deathrattle, give your right-most minion +2/+2 permanently.", null),
        ("BG32_MagicItem_862t", "After you trigger a Deathrattle, give your right-most minion +6/+4 permanently.", null),
        ("BG32_MagicItem_864", "Avenge (2): Give your minions +1/+1.", null),
        ("BG32_MagicItem_864t", "Avenge (2): Give your minions +4/+4.", null),
        ("BG32_MagicItem_907", "After your last minion dies each combat, summon your first Demon that died with its maximum stats.", null),
        ("BG35_MagicItem_701", "Start of Combat: Your Beasts have +1/+1 this combat.", null),
        ("BG35_MagicItem_731", "After a friendly Undead is Reborn, give it Reborn. (3 times per turn.)", null),
        ("BG35_MagicItem_732", "Start of Combat: Destroy your 3 left-most minions. After your last minion dies, resummon them.", null),
        ("BG35_MagicItem_849", "Avenge (3): Give the Attack of your right-most minion to another friendly Dragon.", null),
        ("BG35_MagicItem_871", "Whenever you summon a Beast, give it +7/+7.", null),
        ("BG35_MagicItem_923", "Whenever you cast a spell, give your minions +1/+1 permanently. (+2/+2 while in combat!)", null),
        ("BG36_MagicItem_201", "Whenever a friendly Beast attacks, give it +4/+2.", null),
        ("BG36_MagicItem_205", "After a friendly minion is Reborn, give your minions +2/+2.", null),
        ("BG36_MagicItem_216", "Get a Golden Eternal Knight. After a friendly Undead dies, your Eternal Knights have +4/+2 this game.", null),
        ("BG36_MagicItem_362", "Your Showy Cyclists' Deathrattles give permanent stats.", null),
        ("BG36_MagicItem_403", "Your minions have +1 Attack.", null),
        ("BG36_MagicItem_403t", "Your minions have +2/+1.", null),
        ("BG36_MagicItem_416", "After your Deity awakens, give it Reborn.", null),
        ("BG36_MagicItem_450", "Whenever a Fishbait dies, give your Beasts +4/+4 and improve this.", null),
        // Out-of-pool trinkets back with a rotation (E6b).
        ("BG32_MagicItem_415", "Avenge (2): Trigger a friendly Battlecry.", null),
        ("BG30_MagicItem_432", "Whenever a friendly minion loses Venomous, it gains +4/+4 permanently.", null),
        ("BG30_MagicItem_432t", "Whenever a friendly minion loses Venomous, it gains +14/+14 permanently.", null),
        ("BG35_MagicItem_432", "After you trigger a Deathrattle, this plays a permanent Blood Gem on 3 random friendly minions.", null),
        ("BG30_MagicItem_440", "Once you have space, summon an exact copy of your first Mech that died each combat.", null),
        ("BG32_MagicItem_960", "Start of Combat: Give the highest-Health minion from your hand +4/+4. Once you have space, summon it for this combat only.", null),
        ("BG32_MagicItem_934", "Your minions have +1 Attack.", null),
        ("BG32_MagicItem_820", "Your Impulsive Tricksters' Deathrattles target adjacent minions.", null),
        ("BG30_MagicItem_803", "Your Kaboom Bots' Deathrattles deal 10 extra damage.", null),
        ("BG30_MagicItem_438t", "Whenever you would summon a minion that doesn't fit in your warband, give your minions +5 Attack.", null),
        ("BG35_MagicItem_430", "After a friendly minion with Taunt dies, play a permanent Blood Gem on your Scrapsmiths.", null),
        ("BG30_MagicItem_427", "Whenever a friendly minion takes damage, give another friendly minion +3/+1 permanently.", null),
        ("BG30_MagicItem_427t", "Whenever a friendly minion takes damage, give another friendly minion +6/+2 permanently.", null),
        ("BG30_MagicItem_822", "Once you have space, summon a copy of the first minion you summon each combat.", null),
        ("BG30_MagicItem_822t2", "Once you have space, summon 2 copies of the first minion you summon each combat.", null),

        // quests/: the task's number is the quest's QUEST_PROGRESS_TOTAL from the capture, never printed in the code, so the
        // row holds what each quest counts (the card text renders the number as 0, or the base value).
        ("BG24_Quest_114", "Quest: Summon", null),
        ("BG24_Quest_123", "Quest: Increase a friendly minion's stats", null),
        ("BG24_Quest_124", "friendly minions die.", null),
        ("BG24_Quest_352", "Quest: Have friendly minions attack", null),
        ("BG27_Quest_801", "total Attack.", null),
        ("BG27_Quest_802", "enemy minions.", null),
        ("BG28_Quest_500", "Quest: Cast", null),
        ("BG24_Quest_318", "Quest: Have a friendly Taunt minion attacked", null),
        ("BG24_Quest_320", "Quest: Trigger", null),

        // secrets/: Battlegrounds Secrets (Akazamzarak, the Eleventh Hour anomaly), no golden version. The trigger and numbers
        // the code uses.
        ("TB_Bacon_Secrets_01", "When one of your minions is attacked, summon a 2/3 Poisonous Cobra.", null),
        ("TB_Bacon_Secrets_01b", "When one of your minions is attacked, summon a 2/3 Poisonous Cobra and give it Reborn.", null),
        ("TB_Bacon_Secrets_02", "When one of your minions is attacked, summon three 1/1 Snakes.", null),
        ("TB_Bacon_Secrets_04", "When one of your minions is attacked, summon a copy of it.", null),
        ("TB_Bacon_Secrets_05", "When a friendly minion dies, summon a random minion with the same Cost.", null),
        ("TB_Bacon_Secrets_07", "When one of your minions is attacked, give it Divine Shield.", null),
        ("TB_Bacon_Secrets_07b", "give it Divine Shield. It takes 2 hits to break this combat.", null),
        ("TB_Bacon_Secrets_08", "When one of your minions dies, give a random friendly minion +3/+2.", null),
        ("TB_Bacon_Secrets_10", "When a friendly minion dies, return it to life with 1 Health.", null),
        ("TB_Bacon_Secrets_10b", "When a friendly minion dies, return it to life with full Health and enchantments.", null),
        ("TB_Bacon_Secrets_11", "When your second minion dies in a turn, return it to life.", null),
        ("TB_Bacon_Secrets_12", "When your hero takes fatal damage, prevent it", null),
        ("TB_Bacon_Secrets_14", "After an enemy minion deals 3 or more damage, destroy it.", null),
        ("TB_Bacon_Secrets_15", "When a friendly minion is attacked, summon a 3/3 copy.", null),
        ("TB_Bacon_Secrets_15b", "When a friendly minion is attacked, summon a copy of it.", null),
        ("BG27_Anomaly_575t", "When your hero takes fatal damage in combat, prevent it", null),

        // Relevance audit (AUDIT2, 2026-11-19): Timewarped minions, buddies, hero-power minions, trinkets and the enchantments
        // Start of Combat cards give (TimewarpedAudit.cs, AuditPlayerCards.cs, Buddies.cs, HeroPowerUnits.cs and others).
        ("BG20_HERO_100_Buddy", "After a friendly minion kills an enemy, gain +3 Health permanently.", "After a friendly minion kills an enemy, gain +6 Health permanently."),
        ("BG20_HERO_282_Buddy", "After a friendly minion dies, gain its Attack.", "After a friendly minion dies, gain its Attack twice."),
        ("BG20_HERO_282pe", "+0/+0.", null),
        ("BG21_HERO_030t", "Deathrattle: Summon the highest-Health minion from your hand and give it Divine Shield for this combat.", "Deathrattle: Summon the 2 highest-Health minions from your hand and give them Divine Shield for this combat."),
        ("BG22_HERO_001p_t1e", "Deathrattle: Summon a 1/1 Elemental.", null),
        ("BG22_HERO_305_Buddy", "Whenever you summon a Whelp, gain +2/+2 permanently.", "Whenever you summon a Whelp, gain +4/+4 permanently."),
        ("BG23_HERO_201_Buddy", "After you summon a minion in combat, double its stats.", "After you summon a minion in combat, triple its stats."),
        ("BG25_HERO_103_Buddy", "Whenever a friendly minion dies, gain its maximum stats. (Once per combat.)", "Whenever a friendly minion dies, gain its maximum stats. (Twice per combat.)"),
        ("BG28_Reward_504", "Avenge (3): Get a random Tavern spell.", null),
        ("BG30_MagicItem_303", "Once you have space each combat, summon an Ancestral Automaton.", null),
        ("BG30_MagicItem_410", "Avenge (3): Your Blood Gems give an extra +1 Health this game.", null),
        ("BG30_MagicItem_410t2", "Avenge (4): Your Blood Gems give an extra +1/+1 this game.", null),
        ("BG30_MagicItem_411e", "Deathrattle: Get 2 Blood Gems.", null),
        ("BG30_MagicItem_545", "Avenge (3): Get a random Magnetic minion.", null),
        ("BG30_MagicItem_917e", "Deathrattle: Get a random Spellcraft spell.", null),
        ("BG30_MagicItem_952e", "Deathrattle: Summon a Flourishing Frostling.", null),
        ("BG30_MagicItem_981", "Whenever a friendly minion with no type dies, get a random Tavern spell.", null),
        ("BG30_MagicItem_989t", "Your Undead have +20 Attack.", null),
        ("BG31_HERO_801ptje", "Reborn with full health and enchantments.", null),
        ("BG31_HERO_802pt", "Rally: Deal 2 damage to the target's neighbors. (Improves when you spend Gold!)", "Rally: Deal 4 damage to the target's neighbors. (Improves when you spend Gold!)"),
        ("BG31_HERO_802pt1", "Avenge (4): Summon a 7/7 Interceptor. Then improve this permanently.", "Avenge (4): Summon a 14/14 Interceptor. Then improve this permanently."),
        ("BG31_HERO_802pt5", "Divine Shield. Whenever a friendly minion attacks, give it and this minion +5 Attack permanently.", "Divine Shield. Whenever a friendly minion attacks, give it and this minion +10 Attack permanently."),
        ("BG31_HERO_811t10", "Also damages adjacent minions. Start of Combat: Double this minion's stats. (Morphs each turn!)", "Also damages adjacent minions. Start of Combat: Triple this minion's stats. (Morphs each turn!)"),
        ("BG31_HERO_811t4", "Windfury Rally: Gain Attack equal to your Tier permanently. (Morphs each turn!)", "Windfury Rally: Gain Attack equal to twice your Tier permanently. (Morphs each turn!)"),
        ("BG31_HERO_811t5", "Deathrattle: Deal damage equal to this minion's Attack to a random enemy minion. (Morphs each turn!)", "Deathrattle: Deal damage equal to this minion's Attack to a random enemy minion, twice. (Morphs each turn!)"),
        ("BG31_HERO_811t6", "After a friendly minion kills an enemy, gain +3 Attack permanently. (Morphs each turn!)", "After a friendly minion kills an enemy, gain +6 Attack permanently. (Morphs each turn!)"),
        ("BG31_HERO_811t7", "Stealth. Avenge (1): Gain +1/+1 permanently. (Morphs each turn!)", "Stealth. Avenge (1): Gain +2/+2 permanently. (Morphs each turn!)"),
        ("BG31_HERO_811t8", "Venomous Immune while attacking. (Morphs each turn!)", "Venomous Immune while attacking. (Morphs each turn!)"),
        ("BG32_880", "Deathrattle: Your Tavern spells give an extra +1 Attack this game.", "Deathrattle: Your Tavern spells give an extra +2 Attack this game."),
        ("BG32_HERO_002_Buddy", "Deathrattle: Get a helpful card.", "Deathrattle: Get 2 helpful cards."),
        ("BG32_MagicItem_270t", "Avenge (4): Your Tavern spells give an extra +1/+1 this game.", null),
        ("BG33_924", "Rally: Your Tavern spells give an extra +1 Health this game.", "Rally: Your Tavern spells give an extra +2 Health this game."),
        ("BG34_Giant_034", "Deathrattle: Your Tavern spells give an extra +2/+2 this game.", "Deathrattle: Your Tavern spells give an extra +4/+4 this game."),
        ("BG34_Giant_064", "Whenever a friendly minion gains Attack, give it +3 Health.", "Whenever a friendly minion gains Attack, give it +6 Health."),
        ("BG34_Giant_102", "Windfury Rally: This plays 2 permanent Blood Gems on all your other minions.", "Windfury Rally: This plays 4 permanent Blood Gems on all your other minions."),
        ("BG34_Giant_110", "Divine Shield Rally: Double this minion's stats. (2 times per combat.)", "Divine Shield Rally: Triple this minion's stats. (2 times per combat.)"),
        ("BG34_Giant_202", "After you trigger a Deathrattle, gain +4/+3 permanently.", "After you trigger a Deathrattle, gain +8/+6 permanently."),
        ("BG34_Giant_204", "Taunt, Reborn Deathrattle: Get a Tavern Coin.", "Taunt, Reborn Deathrattle: Get 2 Tavern Coins."),
        ("BG34_Giant_211", "Avenge (3): Get a random Spellcraft spell and Tavern spell.", "Avenge (3): Get 2 random Spellcraft spells and Tavern spells."),
        ("BG34_Giant_302", "Divine Shield Avenge (3): Get a random Mech.", "Divine Shield Avenge (3): Get 2 random Mechs."),
        ("BG34_Giant_304", "Taunt Deathrattle: Get a Spitescale Special.", "Taunt Deathrattle: Get 2 Spitescale Specials."),
        ("BG34_Giant_305", "Avenge (5): Get a Blood Gem. Your Blood Gems give an extra +1/+1 this game.", "Avenge (5): Get 2 Blood Gems. Your Blood Gems give an extra +2/+2 this game."),
        ("BG34_Giant_325", "Deathrattle: Get a copy of the last Tavern spell you cast.", "Deathrattle: Get 2 copies of the last Tavern spell you cast."),
        ("BG34_Giant_327", "Whenever a card is added to your hand, give your Pirates +1/+1.", "Whenever a card is added to your hand, give your Pirates +1/+1 twice."),
        ("BG34_Giant_330", "Deathrattle: Get a copy of the enemy minion that killed this with full Health and enchantments.", "Deathrattle: Get 2 copies of the enemy minion that killed this with full Health and enchantments."),
        ("BG34_Giant_582", "Taunt Deathrattle: Get a random Tavern spell that costs (2) or more.", "Taunt Deathrattle: Get 2 random Tavern spells that cost (2) or more."),
        ("BG34_Giant_584", "Taunt Deathrattle: Get a random Demon.", "Taunt Deathrattle: Get 2 random Demons."),
        ("BG34_Giant_585", "Rally: Get a random Dragon.", "Rally: Get 2 random Dragons."),
        ("BG34_Giant_593", "After you kill a second minion each combat, get a plain copy of it.", "After you kill a second minion each combat, get 2 plain copies of it."),
        ("BG34_Giant_598", "Avenge (4): Get a random Protoss minion.", "Avenge (4): Get 2 random Protoss minions."),
        ("BG34_Giant_605", "Avenge (4): Get a random 1-Cost card from the Minor Timewarp.", "Avenge (4): Get two random 1-Cost cards from the Minor Timewarp."),
        ("BG34_Giant_609", "After you trigger a Deathrattle, give your minions +3/+2 permanently.", "After you trigger a Deathrattle, give your minions +6/+4 permanently."),
        ("BG34_PreMadeChamp_031", "Deathrattle and Avenge (3): Get a Tavern Tempest.", "Deathrattle and Avenge (3): Get 2 Tavern Tempests."),
        ("BG34_PreMadeChamp_091", "Battlecry, Deathrattle, and Rally: Get a random Tavern spell.", "Battlecry, Deathrattle, and Rally: Get 2 random Tavern spells."),
        ("BG35_MagicItem_740e2", "Deathrattle: Give your minions +3/+3 permanently.", null),
        ("BG36_104", "Deathrattle: Your Tavern spells give an extra +4 Health this game.", "Deathrattle: Your Tavern spells give an extra +8 Health this game."),
        ("BG36_MagicItem_217", "After a friendly minion is Reborn, get a plain copy of it. (3 times per combat.)", null),
        ("BG36_MidGameEffect_000t3e2", "Rally: Get a random minion of your most common type.", null),
        ("BG36_MidGameEffect_000t5e2", "Deathrattle: Get a random Tavern spell.", null),
        ("BG36_MidGameEffect_000t80e", "Rally: Get 2 Blood Gems.", null),
        ("BGS_Treasures_030", "Your Battlecries trigger an extra time this turn.", null),
        ("TB_BaconShop_HERO_18_Buddy", "Battlecry, Deathrattle, and Rally: Get a random Bounty.", "Battlecry, Deathrattle, and Rally: Get 2 random Bounties."),
        ("TB_BaconShop_HERO_22_Buddy", "After a friendly minion is Reborn, give it this minion's Attack.", "After a friendly minion is Reborn, give it this minion's Attack twice."),
        ("TB_BaconShop_HERO_29_Buddy", "After a different friendly minion gains stats, gain +1/+1 until next turn.", "After a different friendly minion gains stats, gain +2/+2 until next turn."),
        ("TB_BaconShop_HERO_37_Buddy", "Taunt Deathrattle: Get a random Demon.", "Taunt Deathrattle: Get 2 random Demons."),
        ("TB_BaconShop_HERO_39_Buddy", "Whenever a different minion in your hand or board gains Health, this also gains it.", "Whenever a different minion in your hand or board gains Health, this also gains twice that amount."),
        ("TB_BaconShop_HERO_45_Buddy", "After you kill a second minion each combat, get a plain copy of it.", "After you kill a second minion each combat, get 2 plain copies of it."),
        ("TB_BaconShop_HERO_52_Buddy", "Whenever a friendly minion gains Attack during combat, give it +1 Health permanently.", "Whenever a friendly minion gains Attack during combat, give it +2 Health permanently."),
        ("TB_BaconShop_HERO_53_Buddy", "Whenever a Dragon enters your warband or the Tavern, gain +1/+1.", "Whenever a Dragon enters your warband or the Tavern, gain +2/+2."),
        ("TB_BaconShop_HERO_56_Buddy", "Rally: Get a random Dragon.", "Rally: Get 2 random Dragons."),
        ("TB_BaconShop_HERO_76_Buddy", "Deathrattle: Give a random friendly minion Windfury, Divine Shield, and Taunt.", "Deathrattle: Give 2 random friendly minions Windfury, Divine Shield, and Taunt."),
        ("TB_BaconShop_HERO_92_Buddy", "After you summon a minion of your Tier, give your minions +1/+1.", "After you summon a minion of your Tier, give your minions +2/+2."),
        ("TB_BaconShop_HERO_95_Buddy", "Whenever a friendly Taunt minion is attacked, give your minions +1/+1 permanently.", "Whenever a friendly Taunt minion is attacked, give your minions +2/+2 permanently."),
        ("TB_BaconShop_HP_105t", "After a different friendly Deathrattle minion dies in combat, gain its Deathrattle.", "After a different friendly Deathrattle minion dies in combat, gain its Deathrattle twice."),

        // E7b (2026-11-20): buddies, Battlecruiser upgrades with the enchantment's number, "after N …" cards, Dragon's Eye, Lock
        // and Load (CombatBuddies.cs, BattlecruiserUpgrades.cs, ProgressCards.cs, TimewarpedBoar.cs).
        ("TB_BaconShop_HERO_08_Buddy", "Your first minion that attacks has \"Immune while Attacking\" for one attack only.", "Your first two minions that attack have \"Immune while Attacking\" for one attack only."),
        ("TB_BaconShop_HERO_17_Buddy", "Deathrattle: Deal 4 damage to a random enemy minion for each of your Mechs that died this combat.", "Deathrattle: Deal 8 damage to a random enemy minion for each of your Mechs that died this combat."),
        ("TB_BaconShop_HERO_702_Buddy", "Deathrattle: Summon 2 random Undead.", "Deathrattle: Summon 4 random Undead."),
        ("TB_BaconShop_HERO_43_Buddy", "Deathrattle: Summon and get a random Battlecry minion.", "Deathrattle: Summon and get 2 random Battlecry minions."),
        ("TB_BaconShop_HERO_41_Buddy", "Deathrattle: Make your right-most minion Golden.", "Deathrattle: Make your two right-most minions Golden."),
        ("BG22_HERO_001_Buddy", "After you call upon a new Element, this remembers it. Deathrattle: Call upon those Elements.", "Deathrattle: Call upon those Elements twice."),
        ("BG22_HERO_001p_t1", "Give 4 random friendly minions \"Deathrattle: Summon a 1/1 Elemental.\"", null),
        ("BG22_HERO_001p_t2", "Double your left-most minion's Attack.", null),
        ("BG22_HERO_001p_t3", "Give your right-most minion Divine Shield and Taunt.", null),
        ("BG22_HERO_001p_t4", "Deal 1 damage to 5 random enemy minions.", null),
        ("BG31_HERO_801ptde", "Rally: Give your other minions +0 Attack.", null),
        ("BG31_HERO_801ptd", "Rally: Give your other minions +2 Attack.", null),
        ("BG31_HERO_801ptee", "Deathrattle: Give your left-most minion +0/+0.", null),
        ("BG31_HERO_801pte", "Deathrattle: Give your left-most minion +1/+1.", null),
        ("BG30_MagicItem_931", "After 6 friendly minions die, get a random Beast. (6 left!)", null),
        ("BG30_MagicItem_713", "After 8 friendly minions die, get a random Undead. (8 left!)", null),
        ("BG35_MagicItem_302", "After 5 friendly minions die, get a random Mech. (5 left!)", null),
        ("BG35_MagicItem_700", "After you summon 6 Beasts, get a random Beast. (6 left!)", null),
        ("BG22_HERO_200p", "After 9 friendly minions die, get a random Mech.", null),
        ("BG36_MagicItem_215", "Your Dragons' Battlecries trigger an extra time.", null),
        ("TB_BaconShop_HP_053", "Next combat, get a plain copy of the first minion you kill.", null),
        ("BG22_HERO_000p_Alt", "Once you have space next combat, fire it at a random enemy minion.", null),
        ("BG34_Giant_201", "Whenever every third friendly Timewarped Boar dies, get a random Golden Beast.", "Whenever every third friendly Timewarped Boar dies, get 2 random Golden Beasts."),
    ];

    private static readonly (string Id, string Normal, string? Golden)[] Rows =
        [.. BaseRows, .. Engine37Rows(), .. Pool37Rows(), .. Timewarped37Rows()];

    /// <summary>Ids of rows and tokens that are stale on the fixture until their package fixes them (skipped by the comparisons).</summary>
    private static readonly HashSet<string> Pending = [.. Engine37Pending(), .. Pool37Pending(), .. Timewarped37Pending()];

    /// <summary>Each package's pending ids with the file that lists them.</summary>
    private static readonly (string File, string[] Ids)[] PendingLists =
    [
        ("EffectCardTextGuardTests.Engine37.cs", Engine37Pending()),
        ("EffectCardTextGuardTests.Pool37.cs", Pool37Pending()),
        ("EffectCardTextGuardTests.Timewarped37.cs", Timewarped37Pending()),
    ];

    /// <summary>Tokens the effects summon with printed stats from <see cref="Tokens"/>: card id and factory.</summary>
    private static readonly (string Id, Func<bool, SimMinion> Make)[] TokenStats =
    [
        (Tokens.BeetleId, golden => Tokens.Beetle(golden)),
        (Tokens.SkeletonId, golden => Tokens.Skeleton(golden)),
        (Tokens.MicrobotId, golden => Tokens.Microbot(golden)),
        (Tokens.HelpingHandId, golden => Tokens.HelpingHand(golden)),
        (Tokens.AberrantTentacleId, golden => Tokens.AberrantTentacle(golden)),
        (Tokens.ForagingBatId, golden => Tokens.ForagingBat(golden)),
        (Tokens.SewerRatId, golden => Tokens.SewerRat(golden)),
        (Tokens.HalfShellId, golden => Tokens.HalfShell(golden)),
        (Tokens.EternalKnightId, golden => Tokens.EternalKnight(golden)),
        (Tokens.TastyLobsterId, golden => Tokens.TastyLobster(golden)),
        (Tokens.AmalgamId, golden => Tokens.Amalgam(golden)),
        (Tokens.MonkeyId, golden => Tokens.Monkey(golden)),
        (TimewarpedNightmare.Id, golden => TimewarpedNightmare.Make(golden)),
        ("BG37_515", golden => TimewarpedReplicator.Make(golden)),
    ];

    private static readonly string[] EffectNamespaces =
    [
        "Hearthpulse.Core.Battlegrounds.Effects.Attack",
        "Hearthpulse.Core.Battlegrounds.Effects.Deaths",
        "Hearthpulse.Core.Battlegrounds.Effects.Ongoing",
        "Hearthpulse.Core.Battlegrounds.Effects.Spells",
        "Hearthpulse.Core.Battlegrounds.Effects.Timewarped",
        "Hearthpulse.Core.Battlegrounds.Effects.Rewards",
        "Hearthpulse.Core.Battlegrounds.Effects.Anomalies",
        "Hearthpulse.Core.Battlegrounds.Effects.Player",
        "Hearthpulse.Core.Battlegrounds.Effects.Quests",
        "Hearthpulse.Core.Battlegrounds.Effects.Secrets",
    ];

    private static readonly Lazy<Dictionary<string, CardText>> Cards = new(Load);

    [Fact]
    public void Every_effect_number_still_appears_in_the_latest_card_text()
    {
        var stale = new List<string>();
        foreach (var row in Rows)
        {
            if (!Pending.Contains(row.Id))
            {
                CompareText(stale, row);
            }
        }

        Assert.Empty(stale);
    }

    [Fact]
    public void Summoned_tokens_have_the_latest_printed_stats()
    {
        var stale = new List<string>();
        foreach (var (id, make) in TokenStats)
        {
            if (!Pending.Contains(id))
            {
                CompareStats(stale, id, make);
            }
        }

        Assert.Empty(stale);
    }

    [Fact]
    public void Every_pending_id_is_still_stale()
    {
        var fixedIds = new List<string>();
        foreach (var (file, ids) in PendingLists)
        {
            foreach (var id in ids)
            {
                var stale = new List<string>();
                foreach (var row in Rows.Where(row => row.Id == id))
                {
                    CompareText(stale, row);
                }

                foreach (var (_, make) in TokenStats.Where(token => token.Id == id))
                {
                    CompareStats(stale, id, make);
                }

                if (stale.Count == 0)
                {
                    fixedIds.Add($"{id}: matches the card now (fixed): remove it from {file}");
                }
            }
        }

        Assert.Empty(fixedIds);
    }

    [Fact]
    public void Every_pending_id_has_a_row_or_token()
    {
        var known = Rows.Select(row => row.Id).Concat(TokenStats.Select(token => token.Id)).ToHashSet(StringComparer.Ordinal);
        var listed = PendingLists.SelectMany(list => list.Ids).ToList();

        Assert.Empty(listed.Where(id => !known.Contains(id)).Order(StringComparer.Ordinal));
        Assert.Equal(listed.Count, Pending.Count);
    }

    [Fact]
    public void Every_effect_of_the_effect_folders_has_a_row()
    {
        var registered = typeof(CombatEffect).Assembly.GetTypes()
            .Where(type => type.Namespace is { } ns && EffectNamespaces.Contains(ns, StringComparer.Ordinal))
            .SelectMany(type => type.GetCustomAttributes<CardEffectAttribute>())
            .Select(attribute => attribute.CardId)
            .ToHashSet(StringComparer.Ordinal);
        var rows = Rows.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);

        Assert.Empty(registered.Except(rows).Order(StringComparer.Ordinal));
        Assert.Equal(Rows.Length, rows.Count);
    }

    [Fact]
    public void Every_namespace_with_registered_effects_is_guarded()
    {
        // A new folder under Effects/ (quests came that way) is a new namespace: it goes into EffectNamespaces here and
        // EFFECT_DIRS of tools/effects/gen_effect_texts.py, so its numbers are guarded too.
        var unguarded = typeof(CombatEffect).Assembly.GetTypes()
            .Where(type => type.GetCustomAttributes<CardEffectAttribute>().Any())
            .Select(type => type.Namespace ?? string.Empty)
            .Where(ns => !EffectNamespaces.Contains(ns, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        Assert.Empty(unguarded);
    }

    private static void CompareText(List<string> stale, (string Id, string Normal, string? Golden) row)
    {
        var (id, normal, golden) = row;
        if (!Cards.Value.TryGetValue(id, out var card))
        {
            stale.Add($"{id}: not in the fixture (regenerate it with tools/effects/gen_effect_texts.py)");
            return;
        }

        if (!card.Text.Contains(normal, StringComparison.Ordinal))
        {
            stale.Add($"{id} {card.Name}: expected \"{normal}\", card says \"{card.Text}\"");
        }

        if (golden is null)
        {
            return;
        }

        if (card.Golden is not { } goldenCard)
        {
            stale.Add($"{id} {card.Name}: no golden card in the fixture");
        }
        else if (!goldenCard.Text.Contains(golden, StringComparison.Ordinal))
        {
            stale.Add($"{id} {card.Name} (golden): expected \"{golden}\", card says \"{goldenCard.Text}\"");
        }
    }

    private static void CompareStats(List<string> stale, string id, Func<bool, SimMinion> make)
    {
        var card = Cards.Value[id];
        Compare(stale, $"{id} {card.Name}", make(false), card.Attack, card.Health);
        if (card.Golden is { } golden)
        {
            Compare(stale, $"{id} {card.Name} (golden)", make(true), golden.Attack, golden.Health);
        }
    }

    private static void Compare(List<string> stale, string label, SimMinion token, int? attack, int? health)
    {
        if (token.Attack != attack || token.Health != health)
        {
            stale.Add($"{label}: code {token.Attack}/{token.Health}, card {attack}/{health}");
        }
    }

    private sealed record CardText(string Name, string Text, int? Attack, int? Health, CardText? Golden);

    private static Dictionary<string, CardText> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Effects", "effect-card-texts.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var cards = new Dictionary<string, CardText>(StringComparer.Ordinal);
        foreach (var card in document.RootElement.GetProperty("cards").EnumerateObject())
        {
            var golden = card.Value.TryGetProperty("golden", out var g) ? Read(g, string.Empty, null) : null;
            cards[card.Name] = Read(card.Value, card.Value.GetProperty("name").GetString() ?? string.Empty, golden);
        }

        return cards;
    }

    private static CardText Read(JsonElement element, string name, CardText? golden) =>
        new(name, element.GetProperty("text").GetString() ?? string.Empty, Number(element, "attack"), Number(element, "health"), golden);

    private static int? Number(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;
}
