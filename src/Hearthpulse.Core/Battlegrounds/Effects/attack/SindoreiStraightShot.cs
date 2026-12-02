namespace Hearthpulse.Core.Battlegrounds.Effects.Attack;

/// <summary>
/// Sin'dorei Straight Shot (BG25_016): "Divine Shield, Windfury. Rally: Remove all Bonus Keywords from the target." Golden:
/// same text (only the stats double). Since patch 37.2 the Bonus Keywords are Taunt, Divine Shield, Windfury, Venomous,
/// Reborn and Resilient (<see cref="BonusKeywords.All"/>; Mega-Windfury goes with Windfury). Divine Shield and Windfury are
/// captured keywords; the keywords are removed before damage, so this attack is not absorbed by the target's Divine Shield
/// and a target killed by it does not come back.
/// </summary>
[CardEffect("BG25_016")]
internal sealed class SindoreiStraightShot : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target) => fight.RemoveKeywords(target, BonusKeywords.All);
}
