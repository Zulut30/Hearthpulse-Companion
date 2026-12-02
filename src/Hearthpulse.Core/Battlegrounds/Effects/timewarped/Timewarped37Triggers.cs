using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using Hearthpulse.Core.Battlegrounds.Effects.Spells;

namespace Hearthpulse.Core.Battlegrounds.Effects.Timewarped;

// Timewarped minions of patch 37.2 (season 15, TASK-2026-12-02 P4) with "whenever/after" triggers, and Timewarped
// Hooktail. From the English text and golden text of HearthstoneJSON enUS build 258741. Of these only Timewarped
// Contortionist fought in the owner's log of 2026-12-02 (its TAG_SCRIPT_DATA_NUM_1/2 = 1/1, the printed numbers); the
// others follow the text and the engine's general rules.

/// <summary>
/// Timewarped Bubblebot (BG37_Giant_172): "Start of Combat: Give adjacent minions Divine Shield. If any already have it, it
/// takes 2 more hits to break." Golden: "3 more hits".
/// </summary>
/// <remarks>
/// The Start of Combat resolved before the capture: both neighbours already show Divine Shield, and the extra hits live on
/// them in a form neither HearthstoneJSON 258741 nor the log of 2026-12-02 shows (no enchantment; the Bubblebot was only
/// offered there, never on a board). So the Bubblebot hands them over at the start of the simulated fight. Assumption: a
/// neighbour "already had it" when its card prints Divine Shield; one that shows it without printing it got it from the
/// Bubblebot (a plain shield). The current shield then takes 2 (golden 3) more hits, after any hits of its own.
/// </remarks>
[CardEffect("BG37_Giant_172")]
internal sealed class TimewarpedBubblebot : CombatEffect
{
    public override void OnFightStart(Fight fight, Unit self)
    {
        if (!self.IsOnBoard)
        {
            return;
        }

        var (left, right) = fight.Neighbours(self);
        Grant(fight, left, self.Pick(2, 3));
        Grant(fight, right, self.Pick(2, 3));
    }

    private static void Grant(Fight fight, Unit? unit, int hits)
    {
        if (unit is { IsAlive: true, DivineShield: true } && (unit.Spec.BaseKeywords & Keyword.DivineShield) != 0)
        {
            ExtraShieldHits.Grant(fight, unit, hits);
        }
    }
}

/// <summary>
/// "Its Divine Shield takes N more hits to break" on one minion (Timewarped Bubblebot): when the shield breaks and no other
/// effect kept it, it holds while extra hits are left. Not registered for a card.
/// </summary>
internal sealed class ExtraShieldHits : CombatEffect
{
    private static readonly ExtraShieldHits Instance = new();

    public sealed class State
    {
        public int Remaining;

        public bool Granted;
    }

    public static void Grant(Fight fight, Unit unit, int hits)
    {
        var state = UnitState<State>.Of(unit);
        if (!state.Granted)
        {
            state.Granted = true;
            unit.AddEffect(Instance);
        }

        state.Remaining += hits;
        if (fight.Tracing) fight.Trace($"{unit} Divine Shield takes {state.Remaining} more hits");
    }

    public override void OnFriendlyShieldLost(Fight fight, Unit self, Unit unit)
    {
        // A shield of its own that takes several hits (Dark Paradox) runs first and may already have kept it.
        if (unit != self || self.DivineShield || !self.IsOnBoard)
        {
            return;
        }

        var state = UnitState<State>.Of(self);
        if (state.Remaining > 0)
        {
            state.Remaining--;
            if (fight.Tracing) fight.Trace($"{self} Divine Shield holds ({state.Remaining} more hits)");
            fight.KeepDivineShield(self);
        }
    }
}

/// <summary>
/// Timewarped Cage Gnawer (BG37_Giant_303): "Whenever another friendly Beast attacks, cast Goldrinn's Blessing." Golden:
/// "twice". Before the attack's damage, so the attacking Beast hits with the Blessing already on it.
/// </summary>
[CardEffect("BG37_Giant_303")]
internal sealed class TimewarpedCageGnawer : CombatEffect
{
    public override void OnFriendlyAttack(Fight fight, Unit self, Unit attacker, Unit target)
    {
        if (attacker != self && self.IsAlive && attacker.Is(Tribe.Beast))
        {
            GoldrinnsBlessing.Cast(fight, self, self.Pick(1, 2));
        }
    }
}

/// <summary>
/// Timewarped Soldier (BG37_Giant_521): "Whenever this gains stats, also give the stats to your Deity." Golden: "double
/// the stats". Each buff it gets (<see cref="Fight.Buff"/>, the gained part) goes to the Deity: its sleeping stats, or the
/// awakened minion (<see cref="Deity.Give"/>).
/// </summary>
[CardEffect("BG37_Giant_521")]
internal sealed class TimewarpedSoldier : CombatEffect
{
    public override void AfterFriendlyGainedStats(Fight fight, Unit self, Unit unit, int attack, int health)
    {
        if (unit == self)
        {
            var factor = self.Pick(1, 2);
            Deity.Give(fight, self.Side, attack * factor, health * factor);
        }
    }
}

/// <summary>
/// Timewarped Contortionist (BG37_Giant_806): "Rally: Your Tavern spells give an extra +1/+1 this game." Golden: "+2/+2".
/// Each attack raises the player's Tavern spell bonus for the spells cast later in the fight; the number is the captured
/// TAG_SCRIPT_DATA_NUM_1/2 (1/1 in the log of 2026-12-02), else the printed one.
/// </summary>
[CardEffect("BG37_Giant_806")]
internal sealed class TimewarpedContortionist : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target)
    {
        var (attack, health) = DeathKit.Shown(self, (1, 1), (2, 2));
        TavernBonus.Raise(self.Side, attack, health);
    }
}

/// <summary>
/// Timewarped Endurer (BG37_Giant_811): "After you play a Blood Gem on a minion, give it Resilient until next turn. (3 times
/// per turn.)" Golden: "6 times per turn".
/// </summary>
/// <remarks>
/// Every Blood Gem played on a friendly minion in the fight (<see cref="Fight.PlayBloodGem"/>), the Endurer alive. "Until
/// next turn" outlasts the fight. The uses left this turn are <see cref="Unit.Counter"/>, as for Ossifier: a captured Endurer
/// (one with an entity id) brings its TAG_SCRIPT_DATA_NUM_1 as it is, 0 included (assumption: no log shows the card, and its
/// text has no "left" form); a copy summoned in combat, or a board without capture data, has 3 (golden 6).
/// </remarks>
[CardEffect("BG37_Giant_811")]
internal sealed class TimewarpedEndurer : CombatEffect
{
    public override void OnFightStart(Fight fight, Unit self)
    {
        if (self.Spec.EntityId <= 0 && self.Counter <= 0)
        {
            self.Counter = self.Pick(3, 6);
        }
    }

    public override void OnSummoned(Fight fight, Unit self) => self.Counter = self.Pick(3, 6);

    public override void AfterFriendlyBloodGem(Fight fight, Unit self, Unit target, Unit? source)
    {
        if (self.IsAlive && target.IsAlive && self.Counter > 0)
        {
            self.Counter--;
            fight.GiveKeywords(target, Keyword.Resilient);
        }
    }
}

/// <summary>
/// Timewarped Sabercat (BG37_Giant_823): "Whenever a friendly Deathrattle minion dies, your Tavern spells give an extra +1
/// Attack this game." Golden: "+2 Attack". The Sabercat alive; a minion that gained a Deathrattle counts.
/// </summary>
[CardEffect("BG37_Giant_823")]
internal sealed class TimewarpedSabercat : CombatEffect
{
    public override void AfterFriendlyDeath(Fight fight, Unit self, Unit dead)
    {
        if (self.IsAlive && dead.HasDeathrattle)
        {
            TavernBonus.Raise(self.Side, self.Pick(1, 2), 0);
        }
    }
}

/// <summary>
/// Timewarped Reflector (BG37_Giant_896): "After you cast a Tavern spell on a friendly minion, this casts it on the minion
/// to the left of it." Golden: "… twice".
/// </summary>
/// <remarks>
/// The same spell (its card and effect) is cast again by the player, on the living minion left of the spell's target.
/// Assumption (no log shows the card): a cast of this Reflector does not set itself off again, so the spell moves one
/// minion left, not across the board ("the minion to the left", and the golden "twice" would otherwise double at each
/// step). Another Reflector's cast does set it off.
/// </remarks>
[CardEffect("BG37_Giant_896")]
internal sealed class TimewarpedReflector : CombatEffect
{
    public override void AfterFriendlySpellCast(Fight fight, Unit self, string spellCardId, Unit? target)
    {
        if (!self.IsAlive || !SpellTriggers.AfterTavernSpell(fight) || fight.CurrentSpell.Source == self
            || target is null || target.Side != self.Side || target.Position <= 0)
        {
            return;
        }

        var left = self.Side.Minions[target.Position - 1];
        var spell = fight.CurrentSpell;
        for (var i = self.Pick(1, 2); i > 0 && left.IsAlive; i--)
        {
            fight.CastSpell(new SpellCast(self.Side, spell.CardId, left, self, spell.Resolve, spell.IsTavernSpell));
        }
    }
}

/// <summary>
/// Timewarped Hardlight (BG37_176): "Divine Shield. After a friendly Divine Shield prevents damage, gain that much Attack."
/// Golden: "twice that much Attack". Every friendly shield (its own included) that absorbs a hit of N damage, the
/// Hardlight alive. Its Divine Shield is printed although HearthstoneJSON 258741 gives the normal card no DIVINE_SHIELD
/// mechanic (<see cref="Traits.PrintedKeywordsMissingFromData"/>): a capture reads the shield from the tag, a fresh copy
/// from that list.
/// </summary>
[CardEffect("BG37_176")]
internal sealed class TimewarpedHardlight : CombatEffect
{
    public override void AfterFriendlyShieldPrevented(Fight fight, Unit self, Unit unit, Unit? source, int prevented)
    {
        if (self.IsAlive)
        {
            fight.Buff(self, (int)Math.Min(int.MaxValue, (long)prevented * self.Pick(1, 2)), 0);
        }
    }
}

/// <summary>
/// Timewarped Mecherel (BG37_181): "Divine Shield. After another friendly minion loses Divine Shield, gain Divine Shield."
/// Golden: same text. A Divine Shield it gains this way is a Bonus Keyword gained (<see cref="Fight.GiveKeywords"/>).
/// </summary>
[CardEffect("BG37_181")]
internal sealed class TimewarpedMecherel : CombatEffect
{
    public override void OnFriendlyShieldLost(Fight fight, Unit self, Unit unit)
    {
        if (unit != self && self.IsAlive)
        {
            fight.GiveKeywords(self, Keyword.DivineShield);
        }
    }
}

/// <summary>
/// Timewarped Cutlassier (BG37_516): "Mission: Add 15 cards to your hand for your Tavern spells to give an extra +5/+5 this
/// game. (15 left!)" Golden: "+10/+10".
/// </summary>
/// <remarks>
/// The cards left are the captured TAG_SCRIPT_DATA_NUM_1 (<see cref="Unit.Counter"/>; 15 on a fresh card in the log of
/// 2026-12-02, decision R9 of the task). Each card added to the hand in the fight counts one down; the one that reaches 0
/// raises the Tavern spell bonus for the spells cast later in the fight. 0 at capture (done, or no script data): nothing.
/// The reward is the text's: NUM_2 shows 15 there too, the mission's size, not the bonus.
/// </remarks>
[CardEffect("BG37_516")]
internal sealed class TimewarpedCutlassier : CombatEffect
{
    public override void AfterCardAddedToHand(Fight fight, Unit self, string cardId)
    {
        if (self.Counter <= 0)
        {
            return;
        }

        if (--self.Counter == 0)
        {
            var bonus = self.Pick(5, 10);
            TavernBonus.Raise(self.Side, bonus, bonus);
        }
    }
}

/// <summary>
/// Timewarped Hooktail (BG34_Giant_015): "Whenever you cast a Tavern spell, give your minions +3/+3." Golden: "give your
/// minions +3/+3 twice". Before the spell resolves; "your minions" includes this one.
/// </summary>
[CardEffect("BG34_Giant_015")]
internal sealed class TimewarpedHooktail : CombatEffect
{
    public override void OnFriendlySpellCast(Fight fight, Unit self, in SpellCast spell)
    {
        if (!spell.IsTavernSpell)
        {
            return;
        }

        for (var i = self.Pick(1, 2); i > 0; i--)
        {
            DeathKit.BuffAll(fight, self.Side, Tribe.All, 3, 3);
        }
    }
}
