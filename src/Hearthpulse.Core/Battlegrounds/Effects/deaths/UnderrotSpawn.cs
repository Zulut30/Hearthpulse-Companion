namespace Hearthpulse.Core.Battlegrounds.Effects.Deaths;

/// <summary>
/// Underrot Spawn (BG36_116): "Deathrattle: Summon a 1/1 Tentacle. Give your minions +{0} Attack." (+1). Golden: "Summon
/// two 1/1 Tentacles. Give your minions +{0} Attack." (+2). Patch 37.2 made the Tentacle a 1/1 without Taunt
/// (<see cref="Tokens.AberrantTentacle"/>). In text order: the Tentacles are summoned first, so they get the Attack too.
/// </summary>
[CardEffect("BG36_116")]
internal sealed class UnderrotSpawn : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        fight.SummonAt(self, Tokens.AberrantTentacle(), self.Pick(1, 2));
        DeathKit.BuffAll(fight, self.Side, Tribe.All, DeathKit.Shown1(self, 1, 2), 0);
    }
}
