namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// "Your &lt;tribe&gt; have +X/+Y this game (wherever they are)" in combat: the living friendly minions of the tribe get it
/// now (an Amalgam counts as every tribe), and those summoned later this fight when they arrive (tokens, reborn copies).
/// </summary>
internal static class TribeArmy
{
    public static void Give(Fight fight, Side side, Tribe tribe, int attack, int health)
    {
        foreach (var unit in fight.Alive(side, tribe))
        {
            fight.Buff(unit, attack, health);
        }

        side.AddSummonBuff(tribe, attack, health);
    }
}
