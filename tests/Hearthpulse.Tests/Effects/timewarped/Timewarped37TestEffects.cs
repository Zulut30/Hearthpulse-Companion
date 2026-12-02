using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Attack;
using Hearthpulse.Core.Battlegrounds.Effects.Spells;

namespace Hearthpulse.Tests.Sim.Timewarped;

// Test-only effects for the patch 37.2 package P4 tests (Timewarped37Tests, ReturnedPool37Tests). Registered only through
// EffectRegistry.FromTypes in those tests.

/// <summary>Traces the side's Tavern spell and Blood Gem bonuses ("bonus A/H gems A/H") after friendly attacks, deaths and cards got.</summary>
[CardEffect("TEST_PROBE_BONUS")]
internal sealed class BonusProbe : CombatEffect
{
    public override void AfterFriendlyAttack(Fight fight, Unit self, Unit attacker, Unit target, AttackOutcome outcome) => Trace(fight, self);

    public override void AfterFriendlyDeath(Fight fight, Unit self, Unit dead) => Trace(fight, self);

    public override void AfterCardAddedToHand(Fight fight, Unit self, string cardId) => Trace(fight, self);

    private static void Trace(Fight fight, Unit self)
    {
        var side = self.Side;
        fight.Trace($"bonus {side.Counter(TavernSpells.SpellAttackTag)}/{side.Counter(TavernSpells.SpellHealthTag)} " +
                    $"gems {side.Counter(BloodGems.AttackTag)}/{side.Counter(BloodGems.HealthTag)}");
    }
}

/// <summary>"Battlecry: Gain +1/+1." (a Battlecry another effect triggers).</summary>
[CardEffect("TEST_BC_GROW")]
internal sealed class BattlecryGrow : CombatEffect
{
    public override void Battlecry(Fight fight, Unit self) => fight.Buff(self, 1, 1);
}

/// <summary>"Deathrattle: Give your minions +2/+1."</summary>
[CardEffect("TEST_DR_BUFF_ALL")]
internal sealed class DeathrattleBuffAll : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        foreach (var unit in fight.Alive(self.Side))
        {
            fight.Buff(unit, 2, 1);
        }
    }
}

/// <summary>"Deathrattle: Get a card." (TEST_DR_GET_ONE) and "… 2 cards" (TEST_DR_GET_TWO).</summary>
[CardEffect("TEST_DR_GET_ONE")]
[CardEffect("TEST_DR_GET_TWO")]
internal sealed class DeathrattleGetCards : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        for (var i = self.CardId == "TEST_DR_GET_TWO" ? 2 : 1; i > 0; i--)
        {
            fight.AddToHand(self.Side, "TEST_CARD");
        }
    }
}

/// <summary>"Deathrattle: Summon a 1/1 &lt;id&gt;_T" of the card's tribe (TEST_DR_A, TEST_DR_B); TEST_DR_TWO summons two.</summary>
[CardEffect("TEST_DR_A")]
[CardEffect("TEST_DR_B")]
[CardEffect("TEST_DR_TWO")]
internal sealed class DeathrattleSummonToken : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var token = Tokens.Make(self.CardId + "_T", 1, 1, self.Tribes);
        fight.SummonAt(self, token, self.CardId == "TEST_DR_TWO" ? 2 : 1);
    }
}

/// <summary>"Rally: Cast a Tavern spell that does nothing." (TEST_RALLY_CAST)</summary>
[CardEffect("TEST_RALLY_CAST")]
internal sealed class RallyCast : CombatEffect
{
    private static readonly SpellResolver Nothing = static (Fight _, in SpellCast _) => { };

    public override void OnAttack(Fight fight, Unit self, Unit target) => TavernSpells.Cast(fight, self, "TEST_SPELL", null, Nothing);
}

/// <summary>"Rally: Cast a Tavern spell giving +1/+1 on the minion to the right of this." (TEST_RALLY_SPELL_RIGHT)</summary>
[CardEffect("TEST_RALLY_SPELL_RIGHT")]
internal sealed class RallySpellOnRight : CombatEffect
{
    private static readonly SpellResolver Grow = static (Fight fight, in SpellCast spell) => fight.Buff(spell.Target!, 1, 1);

    public override void OnAttack(Fight fight, Unit self, Unit target)
    {
        var right = self.Position + 1;
        if (right > 0 && right < self.Side.Count)
        {
            TavernSpells.Cast(fight, self, "TEST_SPELL", self.Side.Minions[right], Grow);
        }
    }
}

/// <summary>"Rally: This plays a Blood Gem on all your other minions." (TEST_RALLY_GEM)</summary>
[CardEffect("TEST_RALLY_GEM")]
internal sealed class RallyGemOthers : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target)
    {
        foreach (var unit in fight.Alive(self.Side, except: self))
        {
            BloodGems.Play(fight, self, unit, 1);
        }
    }
}
