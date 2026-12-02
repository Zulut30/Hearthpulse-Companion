using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Spells;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

// Season 15 Missions whose progress moves in combat (patch 37.2, card text of build 258741). Scarlet Survivor's Mission
// (a threshold, no count) is in ScarletSurvivor.cs.

/// <summary>
/// "Mission: Once X, Y. (N left!)": a one-time goal. The count left is the minion's captured TAG_SCRIPT_DATA_NUM_1
/// (<see cref="Unit.Counter"/>), which the log of 2026-12-02 shows counting down in combat: a Crypt Crawler's combat copy
/// (entity 3769, COPIED_FROM_ENTITY_ID 3557) starts at 13 and goes 12, 11 ... 4 with each friendly death (L1184752 to
/// L1186828), a Treasure Parrot 35, 20, 15 with the damage it deals (L1677481, L1678163), an Imp-erial's copy 4, then 3 after
/// one attack on it (L1694611, L1695055). TAG_SCRIPT_DATA_NUM_2 is the count it started from (35, 5, 20, 8, 60 in the same
/// log), except on Crypt Crawler, where it is the reward (10).
/// </summary>
/// <remarks>
/// A count of 0 at capture means the Mission was completed before this combat: nothing happens (R9). A copy summoned in
/// combat (a token, a reborn copy) carries no script data and starts at the printed count (assumption: a fresh copy of
/// the card shows "(N left!)" as printed).
/// </remarks>
internal static class Mission
{
    /// <summary>A minion summoned in combat starts its Mission at the printed count.</summary>
    public static void Start(Unit self, int printed)
    {
        if (self.Spec.ScriptData1 <= 0)
        {
            self.Counter = printed;
        }
    }

    /// <summary>Counts <paramref name="progress"/> towards the Mission; true once, at the moment it completes.</summary>
    public static bool Advance(Fight fight, Unit self, int progress = 1)
    {
        if (self.Counter <= 0 || progress <= 0)
        {
            return false;
        }

        self.Counter = Math.Max(0, self.Counter - progress);
        if (self.Counter > 0)
        {
            return false;
        }

        if (fight.Tracing) fight.Trace($"{(self.Side.IsOpponent ? "their" : "our")} {self} completes its Mission");
        return true;
    }
}

/// <summary>
/// Crypt Crawler (BG37_042): "Mission: Once 18 friendly minions die, your Undead have +10 Attack this game, wherever they
/// are. (18 left!)" Golden: "+20 Attack". Each friendly death while it is on the board counts; on completion
/// <see cref="TribeArmy.Give"/> gives living Undead the Attack and Undead summoned later this fight get it on arrival. The
/// reward is the captured TAG_SCRIPT_DATA_NUM_2 (10 in the log of 2026-12-02), else the text.
/// </summary>
[CardEffect("BG37_042")]
internal sealed class CryptCrawler : CombatEffect
{
    public override void OnSummoned(Fight fight, Unit self) => Mission.Start(self, 18);

    public override void AfterFriendlyDeath(Fight fight, Unit self, Unit dead)
    {
        if (Mission.Advance(fight, self))
        {
            TribeArmy.Give(fight, self.Side, Tribe.Undead, self.Spec.ScriptData2 > 0 ? self.Spec.ScriptData2 : self.Pick(10, 20), 0);
        }
    }
}

/// <summary>
/// Tenacious Thorn-witch (BG37_037): "Mission: Once 8 spells are cast on this, your Blood Gems give an extra +2/+3 this
/// game. (8 left!)" Golden: "+4/+6". Each spell cast on it in combat counts once it resolved (every cast of a multiplied
/// spell counts); on completion the owner's Blood Gem bonus grows for the Blood Gems played later in the fight
/// (<see cref="BloodGemBonus"/>). A Blood Gem a minion plays is not a spell cast (<see cref="Fight.PlayBloodGem"/>).
/// </summary>
[CardEffect("BG37_037")]
internal sealed class TenaciousThornWitch : CombatEffect
{
    public override void OnSummoned(Fight fight, Unit self) => Mission.Start(self, 8);

    public override void AfterFriendlySpellCast(Fight fight, Unit self, string spellCardId, Unit? target)
    {
        if (target == self && Mission.Advance(fight, self))
        {
            BloodGemBonus.Add(fight, self.Side, self.Pick(2, 4), self.Pick(3, 6));
        }
    }
}

/// <summary>
/// Imp-erial (BG37_008): "Taunt, Resilient. Mission: Once this is attacked 5 times, get a random Golden Demon. (5 left!)"
/// Golden: "get two random Golden Demons". An attack counts when it is declared on this minion; the Demon only counts as a
/// card added to the hand (<see cref="CardToHand.AnyCard"/>).
/// </summary>
[CardEffect("BG37_008")]
internal sealed class Imperial : CombatEffect
{
    public override void OnSummoned(Fight fight, Unit self) => Mission.Start(self, 5);

    public override void OnFriendlyAttacked(Fight fight, Unit self, Unit defender, Unit attacker)
    {
        if (defender == self && Mission.Advance(fight, self))
        {
            Get37.Cards(fight, self, CardToHand.AnyCard, self.Pick(1, 2));
        }
    }
}

/// <summary>
/// Bot Launcher (BG37_180): "Divine Shield. Mission: Once 5 friendly minions lose Divine Shield, get two random Magnetic
/// Mechs. (5 left!)" Golden: "four". Its own shield counts too; the Mechs only count as cards added to the hand.
/// </summary>
[CardEffect("BG37_180")]
internal sealed class BotLauncher : CombatEffect
{
    public override void OnSummoned(Fight fight, Unit self) => Mission.Start(self, 5);

    public override void OnFriendlyShieldLost(Fight fight, Unit self, Unit unit)
    {
        if (Mission.Advance(fight, self))
        {
            Get37.Cards(fight, self, CardToHand.AnyCard, self.Pick(2, 4));
        }
    }
}

/// <summary>
/// Crafty Cookfire (BG37_886): "Mission: Once friendly minions gain Bonus Keywords 8 times, get an Elemental of Surprise.
/// (8 left!)" Golden: "two". Each keyword gained counts (<see cref="CombatEffect.OnFriendlyGainedBonusKeyword"/>, once per
/// keyword).
/// </summary>
[CardEffect("BG37_886")]
internal sealed class CraftyCookfire : CombatEffect
{
    public const string ElementalOfSurprise = "BG26_175";

    public override void OnSummoned(Fight fight, Unit self) => Mission.Start(self, 8);

    public override void OnFriendlyGainedBonusKeyword(Fight fight, Unit self, Unit unit, Keyword keyword)
    {
        if (Mission.Advance(fight, self))
        {
            Get37.Cards(fight, self, ElementalOfSurprise, self.Pick(1, 2));
        }
    }
}

/// <summary>
/// Greymist Infiltrator (BG37_863): "Mission: Once this takes 20 damage, get a Big Brann Play. (20 left!)" Golden: "two".
/// Damage a Divine Shield absorbs is not taken; the hit that completes it counts even when it kills the Infiltrator.
/// </summary>
[CardEffect("BG37_863")]
internal sealed class GreymistInfiltrator : CombatEffect
{
    public const string BigBrannPlay = "BGS_Treasures_030";

    public override void OnSummoned(Fight fight, Unit self) => Mission.Start(self, 20);

    public override void OnDamaged(Fight fight, Unit self, Unit? source, int amount)
    {
        if (Mission.Advance(fight, self, amount))
        {
            Get37.Cards(fight, self, BigBrannPlay, self.Pick(1, 2));
        }
    }
}

/// <summary>
/// Loti, Devilsaur Form (BG37_324): "Mission: Once this deals 60 damage, get a random Tier 7 minion. (60 left!)" Golden:
/// "two". The damage it deals (attacks and effects) counts in full; the minion only counts as a card added to the hand.
/// </summary>
[CardEffect("BG37_324")]
internal sealed class LotiDevilsaurForm : CombatEffect
{
    public override void OnSummoned(Fight fight, Unit self) => Mission.Start(self, 60);

    public override void AfterFriendlyDealtDamage(Fight fight, Unit self, Unit dealer, Unit victim, int amount)
    {
        if (dealer == self && Mission.Advance(fight, self, amount))
        {
            Get37.Cards(fight, self, CardToHand.AnyCard, self.Pick(1, 2));
        }
    }
}

/// <summary>
/// Treasure Parrot (BG36_763): "Mission: Once this deals 35 damage, get a Golden Touch. (35 left!)" Golden: "two Golden
/// Touches". The damage it deals counts in full (35, 20, 15 in the log of 2026-12-02).
/// </summary>
[CardEffect("BG36_763")]
internal sealed class TreasureParrot : CombatEffect
{
    public const string GoldenTouch = "BG28_830";

    public override void OnSummoned(Fight fight, Unit self) => Mission.Start(self, 35);

    public override void AfterFriendlyDealtDamage(Fight fight, Unit self, Unit dealer, Unit victim, int amount)
    {
        if (dealer == self && Mission.Advance(fight, self, amount))
        {
            Get37.Cards(fight, self, GoldenTouch, self.Pick(1, 2));
        }
    }
}
