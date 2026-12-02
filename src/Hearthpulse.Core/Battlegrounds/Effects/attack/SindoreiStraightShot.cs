namespace Hearthpulse.Core.Battlegrounds.Effects.Attack;

/// <summary>
/// Sin'dorei Straight Shot (BG25_016): "Divine Shield, Windfury. Rally: Remove all Bonus Keywords from the target." Golden:
/// same text (only the stats double). Since patch 37.2 the Bonus Keywords are Taunt, Divine Shield, Windfury, Venomous,
/// Reborn and Resilient (<see cref="BonusKeywords.All"/>; Mega-Windfury goes with Windfury). Divine Shield and Windfury are
/// captured keywords; the keywords are removed before damage, so this attack is not absorbed by the target's Divine Shield
/// and a target killed by it does not come back.
/// </summary>
/// <remarks>
/// A shield removed this way is not "lost" for "after a friendly minion loses Divine Shield" (Hammer Hero, Light
/// Generator, Bot Launcher): assumption, no Sin'dorei fought in the log of 2026-12-02 (docs/bg-combat-sim.md, season 15).
/// </remarks>
[CardEffect("BG25_016")]
internal sealed class SindoreiStraightShot : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target) => fight.RemoveKeywords(target, BonusKeywords.All);
}
