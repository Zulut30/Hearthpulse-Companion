namespace Hearthpulse.Tests.Sim;

// Patch 37.2 (TASK-2026-12-02), package P4: Timewarped minions and minions back in the pool.
// New rows of the package's effects go to Timewarped37Rows(); the ids whose row is stale on the fixture of build 258741
// stay in Timewarped37Pending() until the package fixes the effect and the row.
public sealed partial class EffectCardTextGuardTests
{
    private static (string Id, string Normal, string? Golden)[] Timewarped37Rows() =>
    [
        // timewarped/ (new in 37.2); spells/GoldrinnsBlessing.cs resolves the spell its casters cast (no [CardEffect])
        ("BG37_320", "Your Beasts have +1/+1 this game", null),
        ("BG37_Giant_172", "Give adjacent minions Divine Shield. If any already have it, it takes 2 more hits to break.", "it takes 3 more hits to break."),
        ("BG37_Giant_300", "Deathrattle: Trigger the Battlecries of adjacent minions.", "Deathrattle: Trigger the Battlecries of adjacent minions twice."),
        ("BG37_Giant_303", "Whenever another friendly Beast attacks, cast Goldrinn's Blessing.", "Whenever another friendly Beast attacks, cast Goldrinn's Blessing twice."),
        ("BG37_Giant_521", "Whenever this gains stats, also give the stats to your Deity.", "Whenever this gains stats, also give double the stats to your Deity."),
        ("BG37_Giant_528", "Deathrattle: Give your Deity +4/+4.", "Deathrattle: Give your Deity +8/+8."),
        ("BG37_Giant_531", "Deathrattle: Give this minion's maximum stats to your Deity.", "Deathrattle: Give double this minion's maximum stats to your Deity."),
        ("BG37_Giant_806", "Rally: Your Tavern spells give an extra +1/+1 this game.", "Rally: Your Tavern spells give an extra +2/+2 this game."),
        ("BG37_Giant_811", "After you play a Blood Gem on a minion, give it Resilient until next turn. (3 times per turn.)", "give it Resilient until next turn. (6 times per turn.)"),
        ("BG37_Giant_820", "Deathrattle: Give your other minions +3 Health.", "Deathrattle: Give your other minions +6 Health."),
        ("BG37_Giant_822", "Give a different friendly Undead \"Deathrattle: Summon a Timewarped Nightmare.\"", "Give a different friendly Undead \"Deathrattle: Summon a Golden Timewarped Nightmare.\""),
        ("BG37_Giant_823", "Whenever a friendly Deathrattle minion dies, your Tavern spells give an extra +1 Attack this game.", "your Tavern spells give an extra +2 Attack this game."),
        ("BG37_Giant_894", "Deathrattle: Give a friendly minion of each type +2/+2 permanently.", "Deathrattle: Give a friendly minion of each type +4/+4 permanently."),
        ("BG37_Giant_896", "After you cast a Tavern spell on a friendly minion, this casts it on the minion to the left of it.", "this casts it on the minion to the left of it twice."),
        ("BG37_Giant_900", "Deathrattle: Summon two 1/1 Plants.", "Deathrattle: Summon four 1/1 Plants."),
        ("BG37_176", "After a friendly Divine Shield prevents damage, gain that much Attack.", "After a friendly Divine Shield prevents damage, gain twice that much Attack."),
        ("BG37_181", "After another friendly minion loses Divine Shield, gain Divine Shield.", "After another friendly minion loses Divine Shield, gain Divine Shield."),
        ("BG37_515", "Deathrattle: Discard your 2 right-most cards to summon a Timewarped Replicator.", "to summon a Golden Timewarped Replicator."),
        ("BG37_516", "Mission: Add 15 cards to your hand for your Tavern spells to give an extra +5/+5 this game.", "for your Tavern spells to give an extra +10/+10 this game."),
        ("BG34_Giant_015", "Whenever you cast a Tavern spell, give your minions +3/+3.", "Whenever you cast a Tavern spell, give your minions +3/+3 twice."),
        ("BG34_Giant_376", "Your Battlecries, Deathrattles, and Rallies trigger twice.", "Your Battlecries, Deathrattles, and Rallies trigger three times."),
        ("BG37_Giant_230", "Battlecry, Deathrattle, and Rally: Get a Lockbox. If you already have one, it opens 1 turn sooner instead.", "Get a Lockbox. If you already have one, it opens 2 turns sooner instead."),
        ("BG37_Giant_302", "Deathrattle: Get a Goldrinn's Blessing.", "Deathrattle: Get 2 Goldrinn's Blessings."),
        ("BG37_Giant_400", "Battlecry, Deathrattle, and Rally: Get a Dragonstorm.", "Battlecry, Deathrattle, and Rally: Get 2 Dragonstorms."),
        ("BG37_Giant_524", "After you cast a spell on this, get a Growing Ooze. (2 times per turn.)", "After you cast a spell on this, get 2 Growing Oozes. (2 times per turn.)"),
        ("BG37_Giant_535", "Battlecry and Deathrattle: Get a Corrupted Coin.", "Battlecry and Deathrattle: Get 2 Corrupted Coins."),
        ("BG37_Giant_816", "Battlecry and Deathrattle: Get a Blood Gem that gives a Quilboar Taunt, Divine Shield, or Reborn.", "Battlecry and Deathrattle: Get 2 Blood Gems"),
        ("BG37_Giant_830", "Battlecry and Deathrattle: Get a Command the Elements.", "Battlecry and Deathrattle: Get 2 copies of Command the Elements."),

        // attack/, deaths/, ongoing/, spells/: minions back in the pool in 37.2
        ("BG33_884", "Whenever a friendly Rally minion attacks, this plays 3 Blood Gems on all your minions.", "Whenever a friendly Rally minion attacks, this plays 6 Blood Gems on all your minions."),
        ("BGS_078", "Rally: Trigger your left-most Deathrattle (except this minion's).", "Rally: Trigger your left-most Deathrattle twice (except this minion's)."),
        ("BG26_160", "Deathrattle: Your Blood Gems give an extra +1 Attack this game.", "Deathrattle: Your Blood Gems give an extra +2 Attack this game."),
        ("BG26_800", "Deathrattle: Summon two 0/1 Cublings with Taunt.", "Deathrattle: Summon four 0/1 Cublings with Taunt."),
        ("BG26_867", "Deathrattle: This plays 3 Blood Gems on all your Quilboar.", "Deathrattle: This plays 6 Blood Gems on all your Quilboar."),
        ("BGS_012", "Deathrattle: Summon plain copies of your first 2 Mechs that died this combat.", "Deathrattle: Summon plain copies of your first 4 Mechs that died this combat."),
        ("BG26_148", "Deathrattle: Get a random Magnetic Mech.", "Deathrattle: Get 2 random Magnetic Mechs."),
        ("BG32_891", "Deathrattle: Get a Staff of Enrichment.", "Deathrattle: Get 2 Staffs of Enrichment."),
        ("BG33_809", "Deathrattle: Get a Sanctify.", "Deathrattle: Get 2 Sanctifies."),
        ("BG34_694", "Deathrattle: Get a Tomb Turning.", "Deathrattle: Get 2 Tomb Turnings."),
        ("BG35_143", "Battlecry and Deathrattle: Get a Deepwater Clan.", "Battlecry and Deathrattle: Get 2 Deepwater Clans."),
        ("BG35_432", "Deathrattle: Get a Blood Gem that also gives a Quilboar Taunt.", "Deathrattle: Get 2 Blood Gems that also give a Quilboar Taunt."),
        ("BGS_121", "Deathrattle: Get a random Elemental.", "Deathrattle: Get 2 random Elementals."),
        ("BG30_124", "Whenever you summon an Undead, gain +2/+2 permanently. (+6/+6 if it doesn't fit!)", "Whenever you summon an Undead, gain +4/+4 permanently. (+12/+12 if it doesn't fit!)"),
        ("BG30_129", "Whenever you would summon an excess minion, give your minions +2/+2 permanently.", "Whenever you would summon an excess minion, give your minions +4/+4 permanently."),
        ("BGS_071", "Whenever you summon a Mech during combat, gain +2 Attack and Divine Shield.", "Whenever you summon a Mech during combat, gain +4 Attack and Divine Shield."),
        ("BG25_032", "Whenever a card is added to your hand, give another friendly Pirate +2/+2.", "Whenever a card is added to your hand, give another friendly Pirate +2/+2, twice."),
        ("BG32_892", "Whenever you cast a Tavern spell, deal 1 damage to your hero and give your Demons +1/+1.", "give your Demons +1/+1, twice."),
        ("BG33_826", "Whenever you cast a Tavern spell, give your Pirates +3/+2.", "Whenever you cast a Tavern spell, give your Pirates +3/+2 twice."),
    ];

    private static string[] Timewarped37Pending() => [];
}
