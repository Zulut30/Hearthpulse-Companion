namespace Hearthpulse.Core.Battlegrounds.Effects.Timewarped;

/// <summary>
/// Timewarped Deios (BG34_Giant_376): "Your Battlecries, Deathrattles, and Rallies trigger twice." Golden: "three times".
/// In the Timewarped pool of patch 37.2 (HearthstoneJSON enUS build 258741, battlegroundsTimewarpCard; TASK-2026-12-02
/// R11).
/// </summary>
/// <remarks>
/// While it lives: friendly deathrattles trigger 1 (golden 2) more times, adding to Titus Rivendare's as every extra
/// deathrattle source of a side does; a Battlecry an effect triggers in combat follows the engine's Battlecry rule (the
/// largest multiplier wins, so with Brann it still triggers twice). A friendly Rally minion's Rally (the attack hook of its
/// effects) runs 1 (golden 2) more times on the same target, from the friendly-attack hook, as Rallying Cry's extra
/// trigger: next to the minion's own Rally rather than strictly after it. No log shows the card (2026-12-02).
/// </remarks>
[CardEffect("BG34_Giant_376")]
internal sealed class TimewarpedDeios : CombatEffect
{
    public override int ExtraDeathrattles(Fight fight, Unit self) => self.Pick(1, 2);

    public override int ExtraBattlecries(Fight fight, Unit self) => self.Pick(1, 2);

    public override void OnFriendlyAttack(Fight fight, Unit self, Unit attacker, Unit target)
    {
        if (!self.IsAlive || !attacker.IsRally)
        {
            return;
        }

        for (var i = self.Pick(1, 2); i > 0 && attacker.IsAlive; i--)
        {
            foreach (var effect in attacker.Effects)
            {
                if ((effect.Hooks & Hook.Attack) != 0)
                {
                    effect.OnAttack(fight, attacker, target);
                }
            }
        }
    }
}
