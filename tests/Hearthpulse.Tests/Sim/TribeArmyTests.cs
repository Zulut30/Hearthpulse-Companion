using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

/// <summary>"Your &lt;tribe&gt; have +X/+Y this game" in combat (<see cref="TribeArmy.Give"/>, contract C1.5 of TASK-2026-12-02).</summary>
public sealed class TribeArmyTests
{
    [Fact]
    public void Living_minions_of_the_tribe_and_ones_summoned_later_get_the_stats()
    {
        // D attacks E 1/12 and dies: its deathrattle gives Beasts +5/+5, then summons a 1/1 Beast in its slot (6/6). E hits the
        // token (pick 0) and the token kills E. The Amalgam counts as a Beast; the Mech does not.
        var result = Fight(
            Side(Minion(1, 1, cardId: "T_ARMY"), Minion(0, 50, cardId: "B", tribes: Tribe.Beast), Minion(0, 50, cardId: "A", tribes: Tribe.All),
                 Minion(0, 50, cardId: "N", tribes: Tribe.Mech)),
            Side(Minion(1, 12)), oursFirst: true, Effects(typeof(BeastArmy)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal((5, 55), Stats(result.Ours, "B"));
        Assert.Equal((5, 55), Stats(result.Ours, "A"));
        Assert.Equal((0, 50), Stats(result.Ours, "N"));
        Assert.Equal((6, 6), Stats(result.Ours, "T"));
    }

    private static (int Attack, int MaxHealth) Stats(IReadOnlyList<SimMinion> board, string cardId)
    {
        var minion = board.Single(m => m.CardId == cardId);
        return (minion.Attack, minion.MaxHealth);
    }

    [CardEffect("T_ARMY")]
    private sealed class BeastArmy : CombatEffect
    {
        public override void Deathrattle(Fight fight, Unit self)
        {
            TribeArmy.Give(fight, self.Side, Tribe.Beast, 5, 5);
            fight.SummonAt(self, Minion(1, 1, cardId: "T", tribes: Tribe.Beast));
        }
    }
}
