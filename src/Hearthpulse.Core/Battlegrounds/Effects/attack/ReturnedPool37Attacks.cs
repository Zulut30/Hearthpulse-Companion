namespace Hearthpulse.Core.Battlegrounds.Effects.Attack;

// Pool minions with an attack trigger that came back to the pool in patch 37.2 (TASK-2026-12-02 P4). From the English text
// and golden text of HearthstoneJSON enUS build 258741; no log of the owner has one of them in a fight.

/// <summary>
/// Bloodsnout Warlord (BG33_884): "Whenever a friendly Rally minion attacks, this plays 3 Blood Gems on all your minions."
/// Golden: "6 Blood Gems". Before the attack's damage, while it lives; every living friendly minion left to right, each
/// getting all its gems before the next, the attacker and itself included. A Rally minion is one whose card prints Rally.
/// </summary>
[CardEffect("BG33_884")]
internal sealed class BloodsnoutWarlord : CombatEffect
{
    public override void OnFriendlyAttack(Fight fight, Unit self, Unit attacker, Unit target)
    {
        if (!self.IsAlive || !attacker.IsRally)
        {
            return;
        }

        foreach (var unit in fight.Alive(self.Side))
        {
            BloodGems.Play(fight, self, unit, self.Pick(3, 6));
        }
    }
}

/// <summary>
/// Monstrous Macaw (BGS_078): "Rally: Trigger your left-most Deathrattle (except this minion's)." Golden (TB_BaconUps_135):
/// "… twice". The left-most living friendly minion with a Deathrattle other than the Macaw, before the Macaw's damage;
/// "Deathrattles trigger twice" effects apply.
/// </summary>
[CardEffect("BGS_078")]
internal sealed class MonstrousMacaw : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target)
    {
        foreach (var unit in self.Side.Minions)
        {
            if (unit != self && unit.IsAlive && unit.HasDeathrattle)
            {
                fight.TriggerDeathrattles(unit, self.Pick(1, 2));
                return;
            }
        }
    }
}
