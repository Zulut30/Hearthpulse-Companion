namespace Hearthpulse.Tests.Sim;

// Patch 37.2 (TASK-2026-12-02), package P3: new pool minions of BG37 and changed pool effects.
// New rows of the package's effects go to Pool37Rows(); the ids whose row is stale on the fixture of build 258741
// stay in Pool37Pending() until the package fixes the effect and the row.
public sealed partial class EffectCardTextGuardTests
{
    private static (string Id, string Normal, string? Golden)[] Pool37Rows() =>
    [
        // deaths/
        ("BG37_014", "Deathrattle: Give your Elementals +2/+2. (Improved by each Elemental you played this game!)", "Deathrattle: Give your Elementals +2/+2 twice. (Improved by each Elemental you played this game!)"),
        ("BG37_051", "Deathrattle: Summon two 1/1 Tentacles. Give them this minion's Attack.", "Deathrattle: Summon four 1/1 Tentacles. Give them this minion's Attack."),
        ("BG37_330", "Deathrattle: Summon a 2/2 Monkey. (Improved by each Tavern spell you've cast this game!)", "Deathrattle: Summon a 4/4 Monkey. (Improved by each Tavern spell you've cast this game!)"),
        ("BG37_900e", "Deathrattle: Summon two 1/1 Skeletons.", null),
        // ongoing/
        ("BG37_042", "Mission: Once 18 friendly minions die, your Undead have +10 Attack this game, wherever they are. (18 left!)", "Mission: Once 18 friendly minions die, your Undead have +20 Attack this game, wherever they are. (18 left!)"),
        ("BG37_037", "Mission: Once 8 spells are cast on this, your Blood Gems give an extra +2/+3 this game. (8 left!)", "Mission: Once 8 spells are cast on this, your Blood Gems give an extra +4/+6 this game. (8 left!)"),
        ("BG37_008", "Taunt, Resilient Mission: Once this is attacked 5 times, get a random Golden Demon. (5 left!)", "Taunt, Resilient Mission: Once this is attacked 5 times, get two random Golden Demons. (5 left!)"),
        ("BG37_180", "Divine Shield. Mission: Once 5 friendly minions lose Divine Shield, get two random Magnetic Mechs. (5 left!)", "Divine Shield. Mission: Once 5 friendly minions lose Divine Shield, get four random Magnetic Mechs. (5 left!)"),
        ("BG37_886", "Mission: Once friendly minions gain Bonus Keywords 8 times, get an Elemental of Surprise. (8 left!)", "Mission: Once friendly minions gain Bonus Keywords 8 times, get two Elementals of Surprise. (8 left!)"),
        ("BG37_863", "Mission: Once this takes 20 damage, get a Big Brann Play. (20 left!)", "Mission: Once this takes 20 damage, get two Big Brann Plays. (20 left!)"),
        ("BG37_324", "Mission: Once this deals 60 damage, get a random Tier 7 minion. (60 left!)", "Mission: Once this deals 60 damage, get two random Tier 7 minions. (60 left!)"),
        ("BG36_763", "Mission: Once this deals 35 damage, get a Golden Touch. (35 left!)", "Mission: Once this deals 35 damage, get two Golden Touches. (35 left!)"),
        ("BG37_887", "Whenever a friendly minion gains a Bonus Keyword, gain +3/+4.", "Whenever a friendly minion gains a Bonus Keyword, gain +3/+4 twice."),
        ("BG37_888", "Whenever a friendly minion gains a Bonus Keyword, give your minions +6/+6.", "Whenever a friendly minion gains a Bonus Keyword, give your minions +6/+6 twice."),
        ("BG37_034", "Whenever a friendly minion gains a Bonus Keyword, this plays 2 Blood Gems on all your minions.", "Whenever a friendly minion gains a Bonus Keyword, this plays 4 Blood Gems on all your minions."),
        ("BG37_019", "After a friendly minion loses Divine Shield, give your minions +1/+1. After you Magnetize, improve this.", "After a friendly minion loses Divine Shield, give your minions +2/+2. After you Magnetize, improve this."),
        ("BG37_178", "After a friendly minion loses Divine Shield, your Tavern spells give an extra +1 Attack this game.", "After a friendly minion loses Divine Shield, your Tavern spells give an extra +2 Attack this game."),
        ("BG37_182", "Taunt Whenever this is attacked, give a different friendly minion Divine Shield.", "Taunt Whenever this is attacked, give 2 different friendly minions Divine Shield."),
        ("BG37_039", "Whenever you would summon an excess minion, give your highest-Health minion +10/+10.", "Whenever you would summon an excess minion, give your highest-Health minion +20/+20."),
        ("BG37_049", "Whenever you summon an Aberration, give it +3 Attack. (Improved by each card you've discarded this game!)", "Whenever you summon an Aberration, give it +6 Attack. (Improved by each card you've discarded this game!)"),
        ("BG37_050", "Whenever you summon an Aberration, give this and your Deity +2/+1.", "Whenever you summon an Aberration, give this and your Deity +4/+2."),
        ("BG37_054", "Avenge (3): Give your Deity +7/+7.", "Avenge (3): Give your Deity +14/+14."),
        ("BG37_323", "Avenge (4): Your Tavern spells give an extra +1/+2 this game.", "Avenge (4): Your Tavern spells give an extra +2/+4 this game."),
        ("BG37_510", "Avenge (4): Deal damage equal to this minion's Attack to the highest-Health enemy minion.", "Avenge (4): Deal damage equal to this minion's Attack to the highest-Health enemy minion, twice."),
        ("BG37_876", "Whenever a friendly Deathrattle minion dies, your Undead have +2 Attack this game (wherever they are).", "Whenever a friendly Deathrattle minion dies, your Undead have +4 Attack this game (wherever they are)."),
        // spells/
        ("BG33_817", "Give your minions with Divine Shield +4 Attack.", null),
        ("BG37_173", "After you cast a spell on this, cast Sanctify.", "After you cast a spell on this, cast Sanctify twice."),
        ("BG37_110", "Whenever you cast a spell on this, summon a 1/1 Skeleton. (3 times per turn.)", "Whenever you cast a spell on this, summon two 1/1 Skeletons. (3 times per turn.)"),
        ("BG37_328", "Whenever you cast a spell on this, give your Beasts +2/+2 this game (wherever they are).", "Whenever you cast a spell on this, give your Beasts +4/+4 this game (wherever they are)."),
        ("BG37_006", "Resilient Whenever this is attacked, get a random Tavern spell.", "Resilient Whenever this is attacked, get 2 random Tavern spells."),
        ("BG37_016", "Battlecry and Deathrattle: Get a random Elemental Invocation.", "Battlecry and Deathrattle: Get 2 random Elemental Invocations."),
        ("BG37_304", "Deathrattle and Rally: Get an Echoing Roar.", "Deathrattle and Rally: Get 2 Echoing Roars."),
        ("BG37_326", "Deathrattle: Get 2 Tavern Dish Bananas.", "Deathrattle: Get 4 Tavern Dish Bananas."),
        ("BG37_327", "Rally: Get a Goldrinn's Blessing.", "Rally: Get 2 Goldrinn's Blessings."),
        ("BG37_514", "Battlecry and Deathrattle: Get a Growing Ooze.", "Battlecry and Deathrattle: Get 2 Growing Oozes."),
        ("BG37_521", "Rally: Get a Growing Ooze.", "Rally: Get 2 Growing Oozes."),
    ];

    private static string[] Pool37Pending() => [];
}
