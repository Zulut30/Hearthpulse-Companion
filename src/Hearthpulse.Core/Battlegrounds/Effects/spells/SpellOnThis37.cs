using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

namespace Hearthpulse.Core.Battlegrounds.Effects.Spells;

// "Whenever / After you cast a spell on this" minions of the BG37 pool (patch 37.2, card text of build 258741), and
// Sanctify, the Tavern spell Surging Sanctifier casts.

/// <summary>
/// Sanctify (BG33_817), Tavern spell: "Give your minions with Divine Shield +4 Attack." The Tavern spell bonus adds to both
/// parts, Health included: the log of 2026-12-02 shows a Sanctify cast at a bonus of +1/+1 (L1291197) giving +5/+1
/// (its enchantment BG33_817e, TAG_SCRIPT_DATA_NUM_1/2 = 5/1, L1295416). "With Divine Shield" is checked when it resolves.
/// </summary>
internal static class Sanctify
{
    public const string Id = "BG33_817";

    public static readonly SpellResolver Spell = Resolve;

    private static void Resolve(Fight fight, in SpellCast spell)
    {
        var (attack, health) = TavernSpells.Stats(spell.Caster, 4, 0);
        foreach (var unit in fight.Alive(spell.Caster))
        {
            if (unit.DivineShield)
            {
                fight.Buff(unit, attack, health);
            }
        }
    }
}

/// <summary>
/// Surging Sanctifier (BG37_173): "After you cast a spell on this, cast Sanctify." Golden: "cast Sanctify twice". After a
/// spell its side cast on it resolved, it casts <see cref="Sanctify"/> (a Tavern spell, the player's cast, without a
/// target: it does not set this off again).
/// </summary>
[CardEffect("BG37_173")]
internal sealed class SurgingSanctifier : CombatEffect
{
    public override void AfterFriendlySpellCast(Fight fight, Unit self, string spellCardId, Unit? target)
    {
        if (target != self)
        {
            return;
        }

        for (var i = 0; i < self.Pick(1, 2); i++)
        {
            TavernSpells.Cast(fight, self, Sanctify.Id, null, Sanctify.Spell);
        }
    }
}

/// <summary>
/// Ossifier (BG37_110): "Whenever you cast a spell on this, summon a 1/1 Skeleton. (3 times per turn.)" Golden: "summon two
/// 1/1 Skeletons". The Skeletons come to its right before the spell resolves.
/// </summary>
/// <remarks>
/// The triggers left this turn are <see cref="Unit.Counter"/>. A captured Ossifier (one with an entity id) brings its
/// TAG_SCRIPT_DATA_NUM_1 as it is, 0 included: combat goes on with what the turn left (assumption; 3 on every Ossifier of
/// the log of 2026-12-02). A copy summoned in combat, or a board without capture data, has 3.
/// </remarks>
[CardEffect("BG37_110")]
internal sealed class Ossifier : CombatEffect
{
    private const int TimesPerTurn = 3;

    public override void OnFightStart(Fight fight, Unit self)
    {
        if (self.Spec.EntityId <= 0 && self.Counter <= 0)
        {
            self.Counter = TimesPerTurn;
        }
    }

    public override void OnSummoned(Fight fight, Unit self) => self.Counter = TimesPerTurn;

    public override void OnFriendlySpellCast(Fight fight, Unit self, in SpellCast spell)
    {
        if (spell.Target != self || self.Counter <= 0)
        {
            return;
        }

        self.Counter--;
        fight.SummonAt(self, Tokens.Skeleton(), self.Pick(1, 2));
    }
}

/// <summary>
/// Elder Moonbeast (BG37_328): "Whenever you cast a spell on this, give your Beasts +2/+2 this game (wherever they are)."
/// Golden: "+4/+4". Living Beasts get it now, Beasts summoned later this fight on arrival (<see cref="TribeArmy.Give"/>).
/// Script data 2/2 in the log of 2026-12-02, else the text.
/// </summary>
[CardEffect("BG37_328")]
internal sealed class ElderMoonbeast : CombatEffect
{
    public override void OnFriendlySpellCast(Fight fight, Unit self, in SpellCast spell)
    {
        if (spell.Target == self)
        {
            var (attack, health) = DeathKit.Shown(self, (2, 2), (4, 4));
            TribeArmy.Give(fight, self.Side, Tribe.Beast, attack, health);
        }
    }
}
