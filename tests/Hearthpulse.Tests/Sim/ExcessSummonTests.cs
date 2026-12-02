using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// <see cref="Fight.ExcessSummon"/>: the minion that did not fit, for "whenever you summon a minion that doesn't fit" (Thundering
/// Abomination needs its tribe), set only while those hooks run.
/// </summary>
public sealed class ExcessSummonTests
{
    [Fact]
    public void Hooks_see_the_minion_that_did_not_fit_and_nothing_after_them()
    {
        // A full board: T_OVER tries to summon an Undead at the start of the fight; T_WATCH reads what did not fit.
        var ours = Side([Minion(0, 5, cardId: "T_OVER"), Minion(0, 5, cardId: "T_WATCH"), .. Enumerable.Range(0, 5).Select(i => Minion(0, 5, cardId: "F" + i))]);

        var result = Fight(ours, Side(Minion(0, 5)), oursFirst: true, Effects(typeof(Overflow), typeof(Watch)));

        Assert.Equal(["excess U Undead"], result.Lines("excess "));
        Assert.Equal(["after: none"], result.Lines("after: "));
    }

    [CardEffect("T_OVER")]
    private sealed class Overflow : CombatEffect
    {
        public override void OnFightStart(Fight fight, Unit self)
        {
            fight.Summon(self.Side, Minion(1, 1, cardId: "U", tribes: Tribe.Undead), self.Side.Count);
            fight.Trace($"after: {fight.ExcessSummon?.CardId ?? "none"}");
        }
    }

    [CardEffect("T_WATCH")]
    private sealed class Watch : CombatEffect
    {
        public override void OnSummonDidNotFit(Fight fight, Unit self) => fight.Trace($"excess {fight.ExcessSummon?.CardId} {fight.ExcessSummon?.Tribes}");
    }
}
