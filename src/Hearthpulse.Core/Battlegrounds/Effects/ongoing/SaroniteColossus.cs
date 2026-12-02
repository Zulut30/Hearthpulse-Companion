using Hearthpulse.Core.Battlegrounds.Effects.Deaths;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// Saronite Colossus (BG37_039): "Whenever you would summon an excess minion, give your highest-Health minion +10/+10."
/// Golden: "+20/+20". Each summon refused for a full board (<see cref="CombatEffect.OnSummonDidNotFit"/>) buffs the living
/// friendly minion with the most Health (itself included; a tie is a random pick). The amount is the captured
/// TAG_SCRIPT_DATA_NUM_1/2 (10/10 in the log of 2026-12-02), else the text.
/// </summary>
/// <remarks>
/// A summon of several minions stops at the first one that does not fit, so it counts once (engine rule, as for Mug of
/// the Sire): assumption, the log of 2026-12-02 has no such summon next to a Colossus.
/// </remarks>
[CardEffect("BG37_039")]
internal sealed class SaroniteColossus : CombatEffect
{
    public override void OnSummonDidNotFit(Fight fight, Unit self)
    {
        if (fight.Best(fight.Alive(self.Side), u => u.Health, self) is not { } highest)
        {
            return;
        }

        var (attack, health) = DeathKit.Shown(self, (10, 10), (20, 20));
        fight.Buff(highest, attack, health);
    }
}
