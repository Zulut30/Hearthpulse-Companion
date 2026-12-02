namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

// Pool minions with a "whenever" trigger that came back to the pool in patch 37.2 (TASK-2026-12-02 P4). From the English
// text and golden text of HearthstoneJSON enUS build 258741; no log of the owner has one of them in a fight.

/// <summary>
/// Thundering Abomination (BG30_124): "Whenever you summon an Undead, gain +2/+2 permanently. (+6/+6 if it doesn't fit!)"
/// Golden: "+4/+4 … (+12/+12 if it doesn't fit!)".
/// </summary>
/// <remarks>
/// Every other friendly Undead summoned while it lives (reborn copies included). The engine's "doesn't fit" hook
/// (<see cref="CombatEffect.OnSummonDidNotFit"/>) does not name the minion, so every summon lost to a full board counts as
/// an Undead (assumption: on the boards that play it they nearly all are).
/// </remarks>
[CardEffect("BG30_124")]
internal sealed class ThunderingAbomination : CombatEffect
{
    public override void AfterFriendlySummoned(Fight fight, Unit self, Unit summoned)
    {
        if (self.IsAlive && summoned.Is(Tribe.Undead))
        {
            var bonus = self.Pick(2, 4);
            fight.Buff(self, bonus, bonus);
        }
    }

    public override void OnSummonDidNotFit(Fight fight, Unit self)
    {
        if (self.IsAlive)
        {
            var bonus = self.Pick(6, 12);
            fight.Buff(self, bonus, bonus);
        }
    }
}

/// <summary>
/// Catacomb Crasher (BG30_129): "Whenever you would summon an excess minion, give your minions +2/+2 permanently." Golden:
/// "+4/+4". Each summon lost to a full board while it lives; every living friendly minion, itself included.
/// </summary>
[CardEffect("BG30_129")]
internal sealed class CatacombCrasher : CombatEffect
{
    public override void OnSummonDidNotFit(Fight fight, Unit self)
    {
        if (!self.IsAlive)
        {
            return;
        }

        var bonus = self.Pick(2, 4);
        foreach (var unit in fight.Alive(self.Side))
        {
            fight.Buff(unit, bonus, bonus);
        }
    }
}

/// <summary>
/// Deflect-o-Bot (BGS_071): "Divine Shield. Whenever you summon a Mech during combat, gain +2 Attack and Divine Shield."
/// Golden (TB_BaconUps_123): "+4 Attack". Every other friendly Mech summoned while it lives; a Divine Shield it lacked is a
/// Bonus Keyword gained.
/// </summary>
[CardEffect("BGS_071")]
internal sealed class DeflectOBot : CombatEffect
{
    public override void WheneverFriendlySummoned(Fight fight, Unit self, Unit summoned)
    {
        if (self.IsAlive && summoned.Is(Tribe.Mech))
        {
            fight.Buff(self, self.Pick(2, 4), 0);
            fight.GiveKeywords(self, Keyword.DivineShield);
        }
    }
}

/// <summary>
/// Peggy Sturdybone (BG25_032): "Whenever a card is added to your hand, give another friendly Pirate +2/+2." Golden: "…
/// +2/+2, twice" (two picks). A random living friendly Pirate other than itself, while it lives.
/// </summary>
[CardEffect("BG25_032")]
internal sealed class PeggySturdybone : CombatEffect
{
    public override void AfterCardAddedToHand(Fight fight, Unit self, string cardId)
    {
        if (!self.IsAlive)
        {
            return;
        }

        for (var i = self.Pick(1, 2); i > 0; i--)
        {
            if (fight.RandomFriendly(self, Tribe.Pirate) is { } pirate)
            {
                fight.Buff(pirate, 2, 2);
            }
        }
    }
}
