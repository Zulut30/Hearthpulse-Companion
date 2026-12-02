using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;

namespace Hearthpulse.Tests.Sim.Ongoing;

// Small effects only the tests of the BG37 pool effects (TASK-2026-12-02 package P3) use: they give keywords, cast spells
// and summon so that the cards under test react. Passed to Effects(...) with the effect under test; the default registry
// never sees them.

/// <summary>Card ids of the test effects below.</summary>
internal static class Pool37Test
{
    public const string GiveTauntAndShield = "TEST_RALLY_TAUNT_SHIELD";
    public const string CastOnTarget = "TEST_RALLY_CAST_ON_TARGET";
    public const string CastAtStart = "TEST_START_TAVERN_SPELL";
    public const string CastOtherAtStart = "TEST_START_OTHER_SPELL";
    public const string RallySummon = "TEST_RALLY_SUMMON";
    public const string Spell = "TEST_SPELL";

    /// <summary>The minion <see cref="CastOnTarget"/> casts on: the left-most living friendly one with this card id.</summary>
    public static readonly string[] TargetCardIds = ["BG37_110", "BG37_173", "BG37_328", "BG37_037"];
}

/// <summary>Rally: give the right-most friendly minion Taunt and Divine Shield (two Bonus Keywords at once).</summary>
[CardEffect(Pool37Test.GiveTauntAndShield)]
internal sealed class RallyGiveTauntAndShield : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target)
    {
        var friends = fight.Alive(self.Side);
        fight.GiveKeywords(friends[^1], Keyword.Taunt | Keyword.DivineShield);
    }
}

/// <summary>Rally: cast a spell on the left-most friendly minion whose card is in <see cref="Pool37Test.TargetCardIds"/>.</summary>
[CardEffect(Pool37Test.CastOnTarget)]
internal sealed class RallyCastOnTarget : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target)
    {
        var spellTarget = fight.Alive(self.Side).FirstOrDefault(u => Pool37Test.TargetCardIds.Contains(u.CardId));
        if (spellTarget is not null)
        {
            fight.CastSpell(new SpellCast(self.Side, Pool37Test.Spell, spellTarget, self, null));
        }
    }
}

/// <summary>When the fight starts, its side casts a Tavern spell without a target.</summary>
[CardEffect(Pool37Test.CastAtStart)]
internal sealed class CastTavernSpellAtStart : CombatEffect
{
    public override void OnFightStart(Fight fight, Unit self) => fight.CastSpell(new SpellCast(self.Side, Pool37Test.Spell, null, self, null));
}

/// <summary>When the fight starts, its side casts a spell that is not a Tavern spell.</summary>
[CardEffect(Pool37Test.CastOtherAtStart)]
internal sealed class CastOtherSpellAtStart : CombatEffect
{
    public override void OnFightStart(Fight fight, Unit self) =>
        fight.CastSpell(new SpellCast(self.Side, Pool37Test.Spell, null, self, null, IsTavernSpell: false));
}

/// <summary>Rally: summon a 1/1 to its right (refused on a full board).</summary>
[CardEffect(Pool37Test.RallySummon)]
internal sealed class RallySummonToken : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target) => fight.SummonAt(self, Tokens.Make("TEST_TOKEN", 1, 1, Tribe.None));
}
