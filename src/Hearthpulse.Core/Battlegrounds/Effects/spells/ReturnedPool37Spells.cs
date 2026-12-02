namespace Hearthpulse.Core.Battlegrounds.Effects.Spells;

// Pool minions with a "whenever you cast a Tavern spell" trigger that came back to the pool in patch 37.2 (TASK-2026-12-02
// P4). From the English text and golden text of HearthstoneJSON enUS build 258741. Before the spell resolves, as Timecap'n
// Hooktail; "your X" includes this one.

/// <summary>
/// Dream Inquisitor (BG32_892): "Whenever you cast a Tavern spell, deal 1 damage to your hero and give your Demons +1/+1."
/// Golden: "… give your Demons +1/+1, twice". The damage to the hero is not simulated: the hero's Health in combat only
/// matters after the fight, and 1 per spell is left out of the damage taken (a small under-count).
/// </summary>
[CardEffect("BG32_892")]
internal sealed class DreamInquisitor : CombatEffect
{
    public override void OnFriendlySpellCast(Fight fight, Unit self, in SpellCast spell)
    {
        if (!spell.IsTavernSpell)
        {
            return;
        }

        for (var i = self.Pick(1, 2); i > 0; i--)
        {
            SpellTriggers.BuffAll(fight, self.Side, 1, 1, Tribe.Demon);
        }
    }
}

/// <summary>
/// Wizened Captain (BG33_826): "Whenever you cast a Tavern spell, give your Pirates +3/+2." Golden: "+3/+2 twice". The
/// number is the captured TAG_SCRIPT_DATA_NUM_1/2 (3/2 in the log of 2026-12-02), else the printed one.
/// </summary>
[CardEffect("BG33_826")]
internal sealed class WizenedCaptain : CombatEffect
{
    public override void OnFriendlySpellCast(Fight fight, Unit self, in SpellCast spell)
    {
        if (!spell.IsTavernSpell)
        {
            return;
        }

        var attack = SpellTriggers.Shown1(self, 3, 3);
        var health = SpellTriggers.Shown2(self, 2, 2);
        for (var i = self.Pick(1, 2); i > 0; i--)
        {
            SpellTriggers.BuffAll(fight, self.Side, attack, health, Tribe.Pirate);
        }
    }
}
