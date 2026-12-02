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

    [Fact]
    public void The_bonus_made_before_the_fight_reaches_beasts_summoned_in_it_from_what_each_side_shows()
    {
        // Ours: the player enchantment BG34_Giant_362pe 4/3 (Power.log 2026-12-02, L503742 has 21/17). Theirs: no player
        // enchantment reaches the capture; a Beast of theirs shows "Spirit of the Beast" 6/6. Each side's D dies first and
        // summons a 1/1 Beast in its slot.
        static SimMinion Dier() => Minion(1, 1, cardId: "T_TOKEN_DR");
        var ours = Side(Dier(), Minion(0, 50, cardId: "B", tribes: Tribe.Beast)) with
        {
            PlayerEnchantments = [new SimEnchantment(SimInputs.BeastArmyPlayerEnchantment) { ScriptData1 = 4, ScriptData2 = 3 }],
        };
        var theirs = Side(Dier(), Minion(0, 50, cardId: "B", tribes: Tribe.Beast) with
        {
            EnchantmentValues = [new SimEnchantment(SimInputs.BeastArmyEnchantment) { ScriptData1 = 6, ScriptData2 = 6 }],
        });

        var result = Fight(ours, theirs, oursFirst: true, Effects(typeof(TokenDeathrattle)));

        Assert.Equal("summoned our T 5/4 at 0", result.Lines("summoned our T")[0]);
        Assert.Equal("summoned their T 7/7 at 0", result.Lines("summoned their T")[0]);
        Assert.Equal(((int, int))(0, 0), SimInputs.BeastBonus(Side(Minion(1, 1, tribes: Tribe.Beast))));
    }

    private static (int Attack, int MaxHealth) Stats(IReadOnlyList<SimMinion> board, string cardId)
    {
        var minion = board.Single(m => m.CardId == cardId);
        return (minion.Attack, minion.MaxHealth);
    }

    [CardEffect("T_TOKEN_DR")]
    private sealed class TokenDeathrattle : CombatEffect
    {
        public override void Deathrattle(Fight fight, Unit self) => fight.SummonAt(self, Minion(1, 1, cardId: "T", tribes: Tribe.Beast));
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
