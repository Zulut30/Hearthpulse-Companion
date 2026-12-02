using Hearthpulse.Core.Battlegrounds.Effects.Spells;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

// Avenge minions of the BG37 pool (patch 37.2, card text of build 258741). X is the printed one: the log of 2026-12-02
// shows TAG_SCRIPT_DATA_NUM_1 = X on Vindictive Preacher (3) and Ribbiting Magician (4).

/// <summary>
/// Vindictive Preacher (BG37_054): "Avenge (3): Give your Deity +7/+7." Golden: "+14/+14". The amount is the captured
/// TAG_SCRIPT_DATA_NUM_2 (7 in the log of 2026-12-02) for both stats, else the text; <see cref="Deity.Give"/> raises the
/// sleeping Deity's stats or buffs the awakened one.
/// </summary>
[CardEffect("BG37_054")]
internal sealed class VindictivePreacher : AvengeEffect
{
    protected override int Threshold(Unit self) => 3;

    protected override void Avenge(Fight fight, Unit self)
    {
        var amount = self.Spec.ScriptData2 > 0 ? self.Spec.ScriptData2 : self.Pick(7, 14);
        Deity.Give(fight, self.Side, amount, amount);
    }
}

/// <summary>
/// Ribbiting Magician (BG37_323): "Avenge (4): Your Tavern spells give an extra +1/+2 this game." Golden: "+2/+4". Raises
/// the owner's Tavern spell bonus (<see cref="TavernSpells.SpellAttackTag"/> / <see cref="TavernSpells.SpellHealthTag"/>)
/// for the spells cast later in the fight, as Wicked Tome does. The numbers are the text's (its TAG_SCRIPT_DATA_NUM_2 is 1
/// in the log of 2026-12-02, which does not tell the Health part).
/// </summary>
[CardEffect("BG37_323")]
internal sealed class RibbitingMagician : AvengeEffect
{
    protected override int Threshold(Unit self) => 4;

    protected override void Avenge(Fight fight, Unit self)
    {
        var attack = self.Side.AddCounter(TavernSpells.SpellAttackTag, self.Pick(1, 2));
        var health = self.Side.AddCounter(TavernSpells.SpellHealthTag, self.Pick(2, 4));
        if (fight.Tracing) fight.Trace($"{(self.Side.IsOpponent ? "their" : "our")} Tavern spells now give +{attack}/+{health} extra");
    }
}

/// <summary>
/// Merciless Warden (BG37_510): "Avenge (4): Deal damage equal to this minion's Attack to the highest-Health enemy minion."
/// Golden: "..., twice". Each time the living enemy minion with the most Health (a tie is a random pick: assumption) takes damage equal
/// to the Warden's Attack then; the golden one picks again for the second hit. A minion the first hit kills dies at the
/// next death phase and is not picked again.
/// </summary>
[CardEffect("BG37_510")]
internal sealed class MercilessWarden : AvengeEffect
{
    protected override int Threshold(Unit self) => 4;

    protected override void Avenge(Fight fight, Unit self)
    {
        for (var i = 0; i < self.Pick(1, 2); i++)
        {
            if (fight.Best(fight.Alive(self.Enemy), u => u.Health, self) is not { } target)
            {
                return;
            }

            fight.DealDamage(self, target, self.Attack);
        }
    }
}
