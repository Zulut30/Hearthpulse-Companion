using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

namespace Hearthpulse.Core.Battlegrounds.Effects.Deaths;

/// <summary>
/// Goldrinn, the Great Wolf (BGS_018): "Deathrattle: Your Beasts have +{0}/+{1} this game (wherever they are)." (+5/+5;
/// golden +10/+10, patch 37.2; it was "+7/+7 until next turn".)
/// </summary>
/// <remarks>
/// In combat that is <see cref="TribeArmy.Give"/>: living friendly Beasts get it now, Beasts summoned later this fight
/// (tokens, reborn copies) when they arrive. The amount is the captured script data (5/5 on every Goldrinn of the log of
/// 2026-12-02), else the printed value. The bonus carried into later fights is the engine's (the Beast bonus at capture).
/// </remarks>
[CardEffect("BGS_018")]
internal sealed class Goldrinn : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var (attack, health) = DeathKit.Shown(self, (5, 5), (10, 10));
        TribeArmy.Give(fight, self.Side, Tribe.Beast, attack, health);
    }
}
