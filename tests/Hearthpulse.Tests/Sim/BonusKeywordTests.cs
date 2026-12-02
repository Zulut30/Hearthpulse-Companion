using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// Season 15 Bonus Keywords (<see cref="BonusKeywords"/>) and the hook "whenever a friendly minion gains a Bonus Keyword"
/// (<see cref="CombatEffect.OnFriendlyGainedBonusKeyword"/>, decision R6 of TASK-2026-12-02): once per keyword the minion
/// did not have, given by <see cref="Fight.GiveKeywords"/>; never for keywords a minion is summoned or reborn with, a
/// shield that holds for another hit, or an enemy minion. The watcher is a test stand-in for Driftaway Djinni (+3/+4).
/// </summary>
public sealed class BonusKeywordTests
{
    private static readonly EffectRegistry Rules = Effects(
        typeof(Watcher), typeof(GiveShield), typeof(GiveTauntAndWindfury), typeof(GiveEnemyShield), typeof(SummonTaunt), typeof(DarkParadoxShield));

    [Fact]
    public void The_set_is_taunt_divine_shield_windfury_venomous_reborn_and_resilient()
    {
        Assert.Equal(
            Keyword.Taunt | Keyword.DivineShield | Keyword.Windfury | Keyword.Venomous | Keyword.Reborn | Keyword.Resilient,
            BonusKeywords.All);
        Assert.Equal(Keyword.None, BonusKeywords.All & (Keyword.Stealth | Keyword.Poisonous | Keyword.MegaWindfury));
    }

    [Fact]
    public void A_minion_given_divine_shield_raises_the_hook_once()
    {
        // The giver attacks first: its "whenever this attacks" shields the target, then kills the 0/1.
        var result = Fight(
            Side(Minion(1, 50, cardId: "T_GIVE_SHIELD"), Minion(0, 50, cardId: "T_TARGET"), Minion(0, 50, cardId: "T_WATCH")),
            Side(Minion(0, 1)), oursFirst: true, Rules);

        Assert.Equal(["gained DivineShield on T_TARGET"], result.Lines("gained"));
        Assert.Equal((3, 54), Stats(result.Ours, "T_WATCH"));
    }

    [Fact]
    public void A_minion_that_already_has_the_keyword_raises_nothing()
    {
        var result = Fight(
            Side(Minion(1, 50, cardId: "T_GIVE_SHIELD"), Minion(0, 50, Keyword.DivineShield, cardId: "T_TARGET"), Minion(0, 50, cardId: "T_WATCH")),
            Side(Minion(0, 1)), oursFirst: true, Rules);

        Assert.Empty(result.Lines("gained"));
        Assert.Equal((0, 50), Stats(result.Ours, "T_WATCH"));
    }

    [Fact]
    public void Two_keywords_given_at_once_raise_the_hook_twice_taunt_first()
    {
        var result = Fight(
            Side(Minion(1, 50, cardId: "T_GIVE_TW"), Minion(0, 50, cardId: "T_TARGET"), Minion(0, 50, cardId: "T_WATCH")),
            Side(Minion(0, 1)), oursFirst: true, Rules);

        Assert.Equal(["gained Taunt on T_TARGET", "gained Windfury on T_TARGET"], result.Lines("gained"));
        Assert.Equal((6, 58), Stats(result.Ours, "T_WATCH"));
    }

    [Fact]
    public void The_watcher_sees_its_own_keyword()
    {
        var result = Fight(
            Side(Minion(1, 50, cardId: "T_GIVE_SHIELD"), Minion(0, 50, cardId: "T_WATCH")),
            Side(Minion(0, 1)), oursFirst: true, Effects(typeof(Watcher), typeof(GiveShieldToWatcher)));

        Assert.Equal(["gained DivineShield on T_WATCH"], result.Lines("gained"));
    }

    [Fact]
    public void A_token_summoned_with_taunt_raises_nothing()
    {
        var result = Fight(
            Side(Minion(1, 50, cardId: "T_SUMMON_TAUNT"), Minion(0, 50, cardId: "T_WATCH")),
            Side(Minion(0, 1)), oursFirst: true, Rules);

        Assert.Single(result.Lines("summoned our T_TOKEN"));
        Assert.Empty(result.Lines("gained"));
    }

    [Fact]
    public void A_reborn_copy_comes_back_with_its_keywords_without_the_hook()
    {
        // The 1/1 dies on its attack, comes back with Taunt (printed) and dies again; the watcher then kills the 1/1 left and
        // takes 1: it gained nothing.
        var result = Fight(
            Side(Minion(1, 1, Keyword.Taunt | Keyword.Reborn, cardId: "T_REBORN"), Minion(2, 50, cardId: "T_WATCH")),
            Side(Minion(1, 3)), oursFirst: true, Rules);

        Assert.Single(result.Lines("reborn"));
        Assert.Empty(result.Lines("gained"));
        Assert.Equal((2, 49), Stats(result.Ours, "T_WATCH"));
    }

    [Fact]
    public void A_shield_given_to_an_enemy_raises_only_the_enemy_side()
    {
        // Our giver shields the minion it attacks (once); both sides have a watcher, only theirs sees it.
        var result = Fight(
            Side(Minion(5, 50, cardId: "T_GIVE_ENEMY"), Minion(0, 50, cardId: "T_WATCH")),
            Side(Minion(0, 1, cardId: "T_TARGET"), Minion(0, 50, cardId: "T_WATCH")), oursFirst: true, Rules);

        Assert.Equal(["gained DivineShield on T_TARGET (their watcher)"], result.Lines("gained"));
        Assert.Equal((0, 50), Stats(result.Ours, "T_WATCH"));
    }

    [Fact]
    public void A_shield_that_holds_for_another_hit_is_not_gained_again()
    {
        // Dark Paradox's shield takes 3 hits (Taunt draws all three): the first two hand it back without "gains a Bonus Keyword".
        var paradox = Minion(0, 50, Keyword.DivineShield | Keyword.Taunt, cardId: "BG36_360t4") with { ScriptData1 = 3 };
        var result = Fight(Side(Minion(1, 50), paradox, Minion(0, 50, cardId: "T_WATCH")), Side(Minion(1, 4)), oursFirst: true, Rules);

        Assert.Equal(2, result.Log.Count(line => line.Contains("Divine Shield holds", StringComparison.Ordinal)));
        Assert.Empty(result.Lines("gained"));
    }

    [Fact]
    public void Of_counts_mega_windfury_as_windfury_and_distinct_counts_living_minions()
    {
        var result = Fight(
            Side(Minion(0, 50, Keyword.MegaWindfury | Keyword.Stealth, cardId: "T_COUNT"), Minion(0, 50, Keyword.Taunt | Keyword.Poisonous)),
            Side(Minion(0, 1)), oursFirst: true, Effects(typeof(Count)));

        Assert.Equal(["of Windfury", "distinct 2"], result.Lines("of ").Concat(result.Lines("distinct")));
    }

    [Fact]
    public void Distinct_counts_only_living_minions()
    {
        // QA Q5/Q7: the Taunt 0/1 takes a lethal hit from their 1/50; in its damage hook it still stands on the board, dying,
        // and its Taunt does not count.
        var result = Fight(Side(Minion(0, 1, Keyword.Taunt, "T_DIST"), Minion(0, 50, cardId: "F")), Side(Minion(1, 50)), oursFirst: false,
                           Effects(typeof(DistinctOnDeath)));

        Assert.Equal(["distinct at death 0 on board"], result.Lines("distinct at death"));
    }

    private static (int Attack, int Health) Stats(IReadOnlyList<SimMinion> board, string cardId)
    {
        var minion = board.Single(m => m.CardId == cardId);
        return (minion.Attack, minion.Health);
    }

    // ------------------------------------------------------------------------------------------- test effects

    /// <summary>Stand-in for Driftaway Djinni: "Whenever a friendly minion gains a Bonus Keyword, gain +3/+4."</summary>
    [CardEffect("T_WATCH")]
    private sealed class Watcher : CombatEffect
    {
        public override void OnFriendlyGainedBonusKeyword(Fight fight, Unit self, Unit unit, Keyword keyword)
        {
            fight.Trace($"gained {keyword} on {unit.CardId}{(self.Side.IsOpponent ? " (their watcher)" : string.Empty)}");
            fight.Buff(self, 3, 4);
        }
    }

    [CardEffect("T_GIVE_SHIELD")]
    private sealed class GiveShield : CombatEffect
    {
        public override void OnAttack(Fight fight, Unit self, Unit target)
        {
            foreach (var unit in fight.Alive(self.Side).Where(u => u.CardId == "T_TARGET"))
            {
                fight.GiveKeywords(unit, Keyword.DivineShield);
            }
        }
    }

    [CardEffect("T_GIVE_SHIELD")]
    private sealed class GiveShieldToWatcher : CombatEffect
    {
        public override void OnAttack(Fight fight, Unit self, Unit target)
        {
            foreach (var unit in fight.Alive(self.Side).Where(u => u.CardId == "T_WATCH"))
            {
                fight.GiveKeywords(unit, Keyword.DivineShield);
            }
        }
    }

    [CardEffect("T_GIVE_TW")]
    private sealed class GiveTauntAndWindfury : CombatEffect
    {
        public override void OnAttack(Fight fight, Unit self, Unit target)
        {
            foreach (var unit in fight.Alive(self.Side).Where(u => u.CardId == "T_TARGET"))
            {
                fight.GiveKeywords(unit, Keyword.Taunt | Keyword.Windfury);
            }
        }
    }

    [CardEffect("T_GIVE_ENEMY")]
    private sealed class GiveEnemyShield : CombatEffect
    {
        public override void OnAttack(Fight fight, Unit self, Unit target)
        {
            if (self.Counter++ == 0)
            {
                fight.GiveKeywords(target, Keyword.DivineShield);
            }
        }
    }

    [CardEffect("T_SUMMON_TAUNT")]
    private sealed class SummonTaunt : CombatEffect
    {
        public override void OnAttack(Fight fight, Unit self, Unit target) => fight.SummonAt(self, Minion(1, 1, Keyword.Taunt, cardId: "T_TOKEN"));
    }

    [CardEffect("T_DIST")]
    private sealed class DistinctOnDeath : CombatEffect
    {
        public override void OnDamaged(Fight fight, Unit self, Unit? source, int amount) =>
            fight.Trace($"distinct at death {BonusKeywords.Distinct(self.Side)}{(self.IsOnBoard && self.IsDying ? " on board" : string.Empty)}");
    }

    [CardEffect("T_COUNT")]
    private sealed class Count : CombatEffect
    {
        public override void OnFightStart(Fight fight, Unit self)
        {
            fight.Trace($"of {BonusKeywords.Of(self)}");
            fight.Trace($"distinct {BonusKeywords.Distinct(self.Side)}");
        }
    }
}
