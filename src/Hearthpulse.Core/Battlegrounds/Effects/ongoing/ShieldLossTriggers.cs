using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Spells;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

// "After a friendly minion loses Divine Shield" (patch 37.2, card text of build 258741): CombatEffect.OnFriendlyShieldLost,
// raised for every friendly minion (this one included) whose shield breaks.

/// <summary>
/// Hammer Hero (BG37_019): "After a friendly minion loses Divine Shield, give your minions +1/+1. After you Magnetize,
/// improve this." Golden: "+2/+2". Magnetizing happens only in the Tavern, so in combat the bonus is the captured
/// TAG_SCRIPT_DATA_NUM_1/2 (1/1 and once 2/2 in the log of 2026-12-02), else the text. "Your minions" includes itself.
/// </summary>
[CardEffect("BG37_019")]
internal sealed class HammerHero : CombatEffect
{
    public override void OnFriendlyShieldLost(Fight fight, Unit self, Unit unit)
    {
        var (attack, health) = DeathKit.Shown(self, (1, 1), (2, 2));
        DeathKit.BuffAll(fight, self.Side, Tribe.All, attack, health);
    }
}

/// <summary>
/// Light Generator (BG37_178): "After a friendly minion loses Divine Shield, your Tavern spells give an extra +1 Attack this
/// game." Golden: "+2 Attack". Raises the owner's Tavern spell Attack bonus (<see cref="TavernSpells.SpellAttackTag"/>) for
/// the spells cast later in the fight, as Wicked Tome does. The amount is the captured TAG_SCRIPT_DATA_NUM_1, else the
/// text (no Light Generator in the log of 2026-12-02).
/// </summary>
[CardEffect("BG37_178")]
internal sealed class LightGenerator : CombatEffect
{
    public override void OnFriendlyShieldLost(Fight fight, Unit self, Unit unit)
    {
        var bonus = self.Side.AddCounter(TavernSpells.SpellAttackTag, DeathKit.Shown1(self, 1, 2));
        if (fight.Tracing) fight.Trace($"{(self.Side.IsOpponent ? "their" : "our")} Tavern spells now give +{bonus} Attack extra");
    }
}

/// <summary>
/// Defense Mechanism (BG37_182): "Taunt. Whenever this is attacked, give a different friendly minion Divine Shield." Golden:
/// "give 2 different friendly minions Divine Shield". When the attack is declared on it, random other living friendly
/// minions without Divine Shield get one (assumption, as Bile Spitter's Venomous: a minion that has it is not picked;
/// with too few candidates, all of them). Each shield given is a gained Bonus Keyword.
/// </summary>
[CardEffect("BG37_182")]
internal sealed class DefenseMechanism : CombatEffect
{
    public override void OnFriendlyAttacked(Fight fight, Unit self, Unit defender, Unit attacker)
    {
        if (defender != self)
        {
            return;
        }

        var candidates = fight.Alive(self.Side, except: self).Where(u => !u.DivineShield).ToList();
        foreach (var minion in DeathKit.Choose(fight, candidates, self.Pick(1, 2), self))
        {
            fight.GiveKeywords(minion, Keyword.DivineShield);
        }
    }
}
