using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// Resilient (season 15, patch 37.2): the keyword as the simulator carries it (contract C1.1 of TASK-2026-12-02). The
/// damage rule comes with the rest of package P1.
/// </summary>
public sealed class ResilientTests
{
    [Fact]
    public void The_mechanic_and_the_printed_list_name_resilient()
    {
        Assert.Equal(Keyword.Resilient, Traits.KeywordsFromMechanics(["RESILIENT"]));
        Assert.True(Traits.PrintsResilient("BG37_005"));
        Assert.True(Traits.PrintsResilient("BG37_Giant_532_G"));
        // Timewarped Endurer gives Resilient; it does not print it.
        Assert.False(Traits.PrintsResilient("BG37_Giant_811"));
    }

    [Fact]
    public void A_reborn_copy_keeps_printed_resilient_but_not_a_gained_one()
    {
        var printed = SimMinion.Create("BG37_005", 1, 4, keywords: Keyword.Resilient | Keyword.Reborn);
        var gained = SimMinion.Create("X", 1, 4, keywords: Keyword.Reborn) with { Resilient = true };

        Assert.True(printed.Resilient);
        Assert.True(printed.RebornCopy().Resilient);
        Assert.Equal(Keyword.Resilient, printed.RebornCopy().Keywords);
        Assert.True(gained.Keywords.HasFlag(Keyword.Resilient));
        Assert.False(gained.RebornCopy().Resilient);
    }

    [Fact]
    public void A_captured_resilient_minion_keeps_it_through_the_fight()
    {
        var result = Fight(Side(Minion(1, 50, Keyword.Resilient, "R")), Side(Minion(0, 1)), oursFirst: true, Effects());

        var minion = Assert.Single(result.Ours);
        Assert.True(minion.Resilient);
        Assert.Equal(Keyword.Resilient, minion.Keywords);
    }

    [Fact]
    public void Resilient_is_given_and_removed_like_the_other_keywords()
    {
        var given = Fight(Side(Minion(0, 5, cardId: "GIVE_RESILIENT")), Side(Minion(0, 5)), oursFirst: true, Effects(typeof(GiveResilient)));
        var removed = Fight(Side(Minion(0, 5, cardId: "STRIP_RESILIENT")), Side(Minion(0, 5, Keyword.Resilient)), oursFirst: true, Effects(typeof(StripResilient)));

        Assert.True(Assert.Single(given.Theirs).Resilient);
        Assert.False(Assert.Single(removed.Theirs).Resilient);
    }

    [CardEffect("GIVE_RESILIENT")]
    private sealed class GiveResilient : CombatEffect
    {
        public override void OnFightStart(Fight fight, Unit self) => fight.GiveKeywords(fight.Alive(self.Enemy)[0], Keyword.Resilient);
    }

    [CardEffect("STRIP_RESILIENT")]
    private sealed class StripResilient : CombatEffect
    {
        public override void OnFightStart(Fight fight, Unit self) => fight.RemoveKeywords(fight.Alive(self.Enemy)[0], Keyword.Resilient);
    }
}
